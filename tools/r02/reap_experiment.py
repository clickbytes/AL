"""Build test-only instrumented owners in a new scratch directory and run quiet CMD trials."""
import argparse
import csv
from contextlib import ExitStack
import json
import os
from pathlib import Path
import shutil
import statistics
from unittest.mock import patch

from publish import (DEFAULT, HOST, ROOT, extract_core, inventory, isolate,
                     publish, require, write)
from quiet import exercise


def substitute(path, before, after):
    text = path.read_text(encoding="utf-8")
    require(text.count(before) == 1, "source mismatch: " + path.name)
    path.write_text(text.replace(before, after), encoding="utf-8")


def instrument(folder, fast):
    program = folder / 'Program.cs'
    substitute(program, 'var workers = listeners.Start(stop.Token);', '''
        var workers = listeners.Start(stop.Token);
        var samples = new (long Time, long Begin, long Wake, long Scanned)[600];
        var startTick = Environment.TickCount64;
        int n = 0;''')
    substitute(program, 'await Task.Delay(250);\n                await sessions.ReapAsync();', '''
                var time = Environment.TickCount64 - startTick;
                long begin = GC.GetTotalAllocatedBytes(true);
                await Task.Delay(250);
                long wake = GC.GetTotalAllocatedBytes(true);
                await sessions.ReapAsync();
                samples[n++] = (time, begin, wake, GC.GetTotalAllocatedBytes(true));''')
    substitute(program, 'await sessions.ReapAsync(all: true);', '''
            await sessions.ReapAsync(all: true);
            using var trace = new StreamWriter(new FileStream(
                Environment.GetEnvironmentVariable("AL_TEST_REAP")!, FileMode.CreateNew));
            foreach (var s in samples.AsSpan(0, n).ToArray())
                trace.WriteLine($"{s.Time},{s.Begin},{s.Wake},{s.Scanned}");''')
    if fast:
        substitute(folder / 'Sessions' / 'SessionDirectory.cs', 'internal Task ReapAsync(bool all = false) =>', '''
    internal Task ReapAsync(bool all = false)
    {
        if (all) return ReapCoreAsync(true);
        foreach (var pair in sessions)
            if (pair.Value.Exited) return ReapCoreAsync(false);
        return Task.CompletedTask;
    }

    private Task ReapCoreAsync(bool all) =>''')


def build(stage, output, variant, package):
    stage.mkdir()
    folder = isolate(stage, tests=True)
    evidence = ROOT / 'docs/evidence/IT-0011/build/rc06/inputs.json'
    require(inventory(folder) == json.loads(evidence.read_bytes()), 'source drift')
    host = folder / 'src' / HOST
    instrument(host, variant == 'B')
    write(output / (variant + '-source.json'), inventory(host))
    release = publish(stage, folder, extract_core(package, stage), HOST, '0.2.0')
    app = stage / 'app'
    original = ROOT / 'artifacts/IT-0011/app'
    require(inventory(original) == json.loads((evidence.parent / 'app.json').read_bytes()), 'RC06 app')
    shutil.copytree(original, app)
    shutil.copyfile(release / (HOST + '.exe'), app / (HOST + '.exe'))
    write(stage / 'app.json', inventory(app))


def measure(app, probe, out, seconds):
    out.mkdir()
    with ExitStack() as stack, patch.dict(os.environ, AL_TEST_REAP=str(out / 'trace.csv')):
        exercise(app, probe, out, seconds, stack)
    return analyze(out, seconds)


def analyze(out, seconds=100):
    with (out / 'trace.csv').open() as stream:
        samples = [tuple(map(int, row)) for row in csv.reader(stream)]
    selected = []
    for (time, begin, wake, scanned), (next_time, end, _, _) in zip(samples, samples[1:]):
        require(time < next_time and begin <= wake <= scanned <= end, 'non-monotonic sample')
        if seconds == 6 or 10000 <= time and next_time <= 90000:
            selected.append((end-begin, wake-begin, scanned-wake, end-scanned, next_time-time))
    require(len(selected) >= (20 if seconds == 6 else 280), 'missing samples')
    keys = ('allocated', 'wait', 'scan', 'rest', 'ms')
    return dict(n=len(selected), median=dict(zip(keys, map(statistics.median, zip(*selected)))),
                total=dict(zip(keys, map(sum, zip(*selected)))))


def run(stage, probe, out, package):
    stage.mkdir()
    out.mkdir(parents=True)
    for variant in 'AB':
        home = stage / variant
        build(home, out, variant, package)
        print(variant, 'smoke', measure(home / 'app', probe, out / ('check-' + variant), 6), flush=True)
    results = {}
    for i, variant in enumerate('ABBA', 1):
        name = f'{i}-{variant}'
        results[name] = measure(stage / variant / 'app', probe, out / name, 100)
        print(name, results[name], flush=True)
    write(out / 'summary.json', results)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('stage', type=Path)
    parser.add_argument('probe', type=Path)
    parser.add_argument('out', type=Path)
    parser.add_argument('--core', type=Path, default=DEFAULT)
    args = parser.parse_args()
    run(args.stage.resolve(), args.probe.resolve(strict=True), args.out.resolve(), args.core.resolve())
