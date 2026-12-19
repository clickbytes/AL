"""Private memory control pair, with no allocation counters inside either owner."""
import argparse
from concurrent.futures import ThreadPoolExecutor
from contextlib import ExitStack
import json
from pathlib import Path
import shutil
import statistics
import time

from publish import (DEFAULT, HOST, ROOT, extract_core, inventory, isolate,
                     publish, require, write)
from quiet import exercise
from reap_experiment import instrument


def prepare(stage, variant, package, out):
    stage.mkdir()
    folder = isolate(stage, tests=True)
    evidence = ROOT / 'docs/evidence/IT-0011/build/rc06'
    require(inventory(folder) == json.loads((evidence/'inputs.json').read_bytes()), 'source drift')
    host = folder / 'src' / HOST
    original = inventory(host)
    core = extract_core(package, stage)
    app = stage / 'app'
    shutil.copytree(ROOT / 'artifacts/IT-0011/app', app)
    require(inventory(app) == json.loads((evidence/'app.json').read_bytes()), 'app drift')
    if variant == 'B':
        instrument(host, True)
        shutil.copyfile(ROOT / 'src' / HOST / 'Program.cs', host / 'Program.cs')
        diff = {k for k, v in inventory(host).items() if v != original[k]}
        require(diff == {'Sessions/SessionDirectory.cs'}, 'unexpected code change')
        release = publish(stage, folder, core, HOST, '0.2.0')
        shutil.copyfile(release / (HOST + '.exe'), app / (HOST + '.exe'))
    write(out / (variant + '-source.json'), inventory(host))
    write(stage / 'app.json', inventory(app))
    return app


def measure(app, probe, out):
    out.mkdir()
    with ExitStack() as stack:
        exercise(app, probe, out, 720, stack)
    return analyze(out)


def analyze(folder):
    samples = [json.loads(row) for row in (folder / 'absence.jsonl').read_text().splitlines()]
    require(samples[0]['seconds'] < 1 and samples[-1]['seconds'] >= 720 and
            all(0 < b['seconds'] - a['seconds'] < 15 for a, b in zip(samples, samples[1:])), 'sampling')
    def medians(low):
        rows = [r for r in samples if low <= r['seconds'] < low + 120]
        require(len(rows) >= 11, 'sample count')
        return [statistics.median(r['private'] for r in rows)/2**20,
                statistics.median(r['handles'] for r in rows)]
    first, last = medians(0), medians(600)
    return dict(first=first, last=last, change=[b-a for a, b in zip(first, last)])


def run(stage, probe, out, package):
    stage.mkdir()
    out.mkdir(parents=True)
    apps = {k: prepare(stage/k, k, package, out) for k in 'AB'}
    with ThreadPoolExecutor(max_workers=2) as pool:
        start = time.time_ns()
        jobs = {k: pool.submit(measure, apps[k], probe, out/k) for k in 'AB'}
        result = {k: job.result() for k, job in jobs.items()}
    write(out / 'summary.json', dict(start=start, finish=time.time_ns(), results=result))
    print(result)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('stage', type=Path)
    parser.add_argument('probe', type=Path)
    parser.add_argument('out', type=Path)
    parser.add_argument('--core', type=Path, default=DEFAULT)
    args = parser.parse_args()
    run(args.stage.resolve(), args.probe.resolve(strict=True), args.out.resolve(), args.core.resolve())
