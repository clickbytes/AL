"""Run one sequential measurement phase on the pinned lab. Pass --trial for calibration."""
import argparse
import json
import platform
from pathlib import Path
import subprocess
import sys
import time

import psutil

from publish import ROOT, digest, inventory, require, write
from timing import harness, limits, schedule, verify_clock


def measure(stage, witness, phase, trial):
    evidence = ROOT / 'docs/evidence/IT-0011'
    plan = json.loads((evidence / 'perf/protocol.json').read_bytes())
    folder = trial if trial else evidence / 'perf'
    guests = folder if trial else evidence / 'sandbox'
    folder.mkdir(exist_ok=True, parents=True)
    require(digest(stage / 'app.json') == plan['appManifest'] and
            digest(witness) == plan['witness'] and plan['tools'] == harness(), 'wrong tools or publication')
    for mode in ('lab', 'comparison'):
        path = stage / (mode + '.json')
        require(digest(path) == plan['bundles'][mode] and inventory(stage / mode) == json.loads(path.read_bytes()),
                'changed bundle')
    rows = list(schedule(phase, plan['candidate'], 1 if trial else plan['blocksABBA'],
                         2 if trial else plan['startsPerMode']))
    targets = [(guests if tool == 'sandbox' else folder) / name for tool, _, name, _ in rows]
    require(not any(p.exists() or p.with_suffix('.log').exists() for p in targets), 'new paths required')
    write(folder / f'{phase}.json', dict(phase=phase, trial=bool(trial), tools=harness(),
          appManifest=plan['appManifest'], os=platform.platform(), python=platform.python_version(),
          cpuCount=psutil.cpu_count(), psutil=psutil.__version__, boot=psutil.boot_time()))
    if not trial:
        low, high = limits(plan, phase)
        require(time.time() < high, 'window closed')
        time.sleep(max(0, low - time.time() + .10))
    with (folder / f'{phase}.jsonl').open('x') as history:
        for (tool, mode, name, args), path in zip(rows, targets, strict=True):
            cmd = [sys.executable, '-B', Path(__file__).with_name(tool + '.py'), stage / mode]
            if tool == 'compositor':
                cmd.append(witness)
            cmd.extend([path, *args])
            with path.with_suffix('.log').open('xb') as log:
                row = dict(name=name, tool=tool, mode=mode, args=args,
                           beginUtc=time.time_ns(), beginTick=time.perf_counter_ns())
                run = subprocess.run(cmd, stdout=log, stderr=subprocess.STDOUT)
                row.update(endTick=time.perf_counter_ns(), endUtc=time.time_ns(), exit=run.returncode)
            print(json.dumps(row), file=history, flush=True)
            print(name, run.returncode, round((row['endTick']-row['beginTick'])/1e9, 2), flush=True)
            require(run.returncode == 0, name)
    verify_clock(folder, plan, phase, trial=bool(trial))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('stage', type=Path)
    parser.add_argument('witness', type=Path)
    parser.add_argument('phase', choices=['T10', 'P10'])
    parser.add_argument('--trial', type=Path, help='New directory for a small, out-of-window calibration.')
    args = parser.parse_args()
    measure(args.stage.resolve(), args.witness.resolve(), args.phase, args.trial.resolve() if args.trial else None)
