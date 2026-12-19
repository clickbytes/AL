"""Protocol and chronological checks shared by the Windows runner and offline replay."""
from datetime import datetime
import json
from pathlib import Path

from publish import digest, require


def schedule(phase, candidate, blocks, count):
    if phase == 'T10':
        for mode in ('cold-process', 'warm'):
            yield 'startup', 'lab', candidate + '-' + mode, [mode, '--count', str(count)]
        yield 'idle', 'lab', candidate + '-idle', []
        yield 'sandbox', 'lab', candidate + '-starts', ['--count', str(count)]
    elif phase == 'P10':
        for i, mode in enumerate(('lab', 'comparison', 'comparison', 'lab') * blocks, 1):
            yield 'compositor', mode, f'{candidate}-{i:02}-{mode}', []
    else:
        raise ValueError(phase)


def limits(plan, phase):
    return [int(datetime.fromisoformat(x).timestamp()) for x in plan['windows'][phase]]


def harness():
    base = Path(__file__).resolve().parent
    names = ('timing.py', 'measure.py', 'startup.py', 'idle.py', 'compositor.py', 'sandbox.py',
             'Guest.ps1', 'gpu.py', 'metrics.py', 'echo.py', 'lifecycle.py', 'publish.py')
    return {k: digest(base / k) for k in names}


def verify_clock(folder, plan, phase, trial=False, archive=False):
    data = json.loads((folder / f'{phase}.json').read_bytes())
    rows = [json.loads(line) for line in (folder / f'{phase}.jsonl').read_bytes().splitlines()]
    require(data['phase'] == phase and data['trial'] is trial and
            data['appManifest'] == plan['appManifest'], 'run metadata')
    require(data['tools'] == plan['tools'] and (archive or data['tools'] == harness()), 'harness revision')
    cases = list(schedule(phase, plan['candidate'], 1 if trial else plan['blocksABBA'],
                          2 if trial else plan['startsPerMode']))
    require(len(rows) == len(cases), 'run length')
    low, high = limits(plan, phase)
    last_utc = last_tick = 0
    for row, (tool, mode, name, args) in zip(rows, cases, strict=True):
        require((row['tool'], row['mode'], row['name'], row['args'], row['exit']) ==
                (tool, mode, name, args, 0), 'unexpected sequence')
        require(last_utc <= row['beginUtc'] < row['endUtc'] and
                last_tick <= row['beginTick'] < row['endTick'], 'overlapping measurements')
        require(abs((row['endUtc'] - row['beginUtc']) - (row['endTick'] - row['beginTick'])) < 10**9,
                'clock discontinuity')
        if not trial:
            require(low*10**9 <= row['beginUtc'] < row['endUtc'] <= high*10**9, 'outside ' + phase)
        last_utc, last_tick = row['endUtc'], row['endTick']
        if tool == 'sandbox':
            continue  # Guest Stopwatch runs on an independent clock.
        current = folder / name
        if tool == 'startup':
            records = [json.loads(line) for line in (current / 'samples.jsonl').read_bytes().splitlines()]
            start, end = records[0]['launchNs'], records[-1]['gpuEndNs']
        else:
            report = json.loads((current / ('window.json' if tool == 'idle' else 'paint.json')).read_bytes())
            start = report['MainTick'] * 10**9 // report['Frequency']
            if tool == 'idle':
                end = json.loads((current / 'memory.jsonl').read_bytes().splitlines()[-1])['ns']
            else:
                end = report['Samples'][-1]['ReadbackTick'] * 10**9 // report['Frequency']
        require(row['beginTick'] <= start <= end <= row['endTick'], 'QPC outside recorded run')
    return rows
