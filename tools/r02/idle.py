"""Sample the already drawn, inactive, single-session test Desktop after warm-up."""
import argparse
from collections import Counter
from contextlib import ExitStack
import json
import os
from pathlib import Path
import subprocess
import time
import uuid

import psutil

from echo import find_tree, sample
from gpu import sample_gpu
from lifecycle import cleanup, dump, require, sha
from metrics import stats


def analyze(out):
    ready = json.loads((out / 'window.json').read_bytes())
    rows = [json.loads(line) for line in (out / 'memory.jsonl').read_bytes().splitlines()]
    meta = json.loads((out / 'run.json').read_bytes())
    require(ready['Passed'] and ready['Mode'] == 'idle' and ready['Instance'] == meta['instance']
            and meta['pids']['desktop'] == ready['ProcessId'], 'identity')
    require(rows[0]['ns'] - ready['ReadyTick'] * 10**9 // ready['Frequency'] >= 30*10**9, 'warmup')
    duration = (rows[-1]['ns'] - rows[0]['ns'])/10**9
    require(duration >= 60 and len(rows) >= 60, 'duration')
    for a, b in zip(rows, rows[1:]):
        require(0 < b['ns'] - a['ns'] < 4*10**9, 'sampling_gap')
    result = dict(seconds=duration, processes={})
    for key in meta['pids']:
        cpu = [row[key]['cpu'] for row in rows]
        require(cpu == sorted(cpu), "cpu_counter")
        share = (cpu[-1] - cpu[0])*100/duration
        result['processes'][key] = dict(privateMiB=stats(r[key]['private']/2**20 for r in rows),
                                        rssMiB=stats(r[key]['rss']/2**20 for r in rows),
                                        handles=stats(r[key]['handles'] for r in rows),
                                        cpuOne=round(share, 4), cpuAll=round(share/meta['processors'], 5))
    result['sumPrivateMiB'] = stats(sum(r[k]['private'] for k in meta['pids'])/2**20 for r in rows)
    gpu = [r['gpu'] for r in rows if 'gpu' in r and r['gpu']['available']]
    result['gpuMiB'] = {k: stats(g[k]/2**20 for g in gpu)
                        for k in ['shared', 'dedicated', 'committed']} if gpu else None
    if 'birth' in meta:
        attempts = [r['gpu'] for r in rows if 'gpu' in r]
        require(len(attempts) == 9 and all('gpu' in r for r in rows[::10]), 'gpu sampling')
        result['gpuCoverage'] = dict(attempted=len(attempts), available=len(gpu),
                                     errors=dict(Counter(g['reason'] for g in attempts if not g['available'])))
    return result


def execute(bundle, out, stack):
    env = dict(os.environ, AL_SESSION_INSTANCE=str(uuid.uuid4()))
    owner = subprocess.Popen([bundle / 'AL.SessionHost.exe'], cwd=bundle, env=env,
                             creationflags=subprocess.CREATE_NO_WINDOW)
    stack.callback(cleanup, owner)
    time.sleep(.3)
    gui = subprocess.Popen([bundle / 'AL.Desktop.exe', '--perf', 'idle', out / 'window.json'],
                           env=env, cwd=bundle)
    stack.callback(cleanup, gui)
    start = time.monotonic()
    time.sleep(2)
    require(gui.poll() is None and owner.poll() is None, "early_exit")
    tree = find_tree(owner, gui, bundle)
    require(set(tree) == {'owner', 'desktop', 'shell', 'console'}, "processes")
    meta = dict(pids={k: p.pid for k, p in tree.items()}, processors=psutil.cpu_count(),
                birth={k: p.create_time() for k, p in tree.items()}, instance=env['AL_SESSION_INSTANCE'],
                images={p.relative_to(bundle).as_posix(): sha(p) for p in bundle.rglob('*.exe')})
    dump(out / 'run.json', meta)
    with (out / 'memory.jsonl').open('x') as stream:
        for i in range(81):
            time.sleep(max(0, 33 + i - (time.monotonic()-start)))
            row = sample(tree)
            if i % 10 == 0:
                row['gpu'] = sample_gpu(gui.pid)
            print(json.dumps(row), file=stream, flush=True)
    require(gui.wait(timeout=20) == 0 and owner.wait(timeout=12) == 0, 'exit')
    summary = analyze(out)
    dump(out / 'summary.json', summary)
    print(summary['processes']['desktop'])


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("bundle", type=Path)
    parser.add_argument("out", type=Path)
    a = parser.parse_args()
    a.out.mkdir(parents=True)
    with ExitStack() as stack:
        execute(a.bundle.resolve(strict=True), a.out.resolve(), stack)
