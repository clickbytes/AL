"""Recompute R02 aggregates from the saved samples on Windows. Do not start a GUI."""
import json
from pathlib import Path
import uuid

import compositor
import idle
import sandbox
import startup
from metrics import stats
from verify_sessions import read, lines, require


def programs(manifest):
    return {k: v for k, v in manifest.items() if k.endswith('.exe')}


def check_time(row, report):
    require(report['Mode'] == 'start' and report['Passed'] and not report['Error'], 'readiness')
    require(row['pid']['desktop'] == report['ProcessId'] and row['pid']['owner'] == report['OwnerProcessId']
            and row['ownerBirth'] == report['OwnerStartedUtcTicks'] and row['generation'] == report['Generation']
            and row['instance'] == report['Instance'] and uuid.UUID(report['Instance']).int
            and uuid.UUID(report['Generation']).int, 'startup identity')
    freq = report['Frequency']
    main, prompt, ready = [report[k] * 10**9 // freq for k in ('MainTick', 'PromptTick', 'ReadyTick')]
    start = row['launchNs']
    require(start <= main <= prompt <= ready < row['memory']['ns'] <= row['gpuEndNs'], 'startup timing')
    require(row['readyMs'] == (ready-start)/1e6 and row['mainMs'] == (main-start)/1e6, 'startup delta')
    require(set(row['pid']) == {'owner', 'desktop', 'console', 'shell'} and
            len(set(row['pid'].values())) == 4 and all(v > 0 for v in row['pid'].values()), 'startup tree')


def starts(folder: Path, lab, mode, count):
    require(programs(lab) == read(folder / 'images.json'), 'startup images')
    rows = [json.loads(line) for line in lines(folder / 'samples.jsonl')]
    for index, row in enumerate(rows):
        check_time(row, read(folder / f'window-{index:02}.json'))
    require(all(a['gpuEndNs'] < b['launchNs'] for a, b in zip(rows, rows[1:])), 'launch order')
    if mode == 'warm':
        primer = read(folder / 'primer-metrics.json')
        check_time(primer, read(folder / 'primer.json'))
        require(all(primer[k] == rows[0][k] for k in ('generation', 'ownerBirth', 'instance'))
                and primer['pid']['owner'] == rows[0]['pid']['owner']
                and primer['gpuEndNs'] < rows[0]['launchNs'], 'warm primer')
    if 'desktopBirth' in rows[0] or count >= 20:
        launches = ([primer] if mode == 'warm' else []) + rows
        require(len({(r['pid']['desktop'], r['desktopBirth']) for r in launches}) == len(launches)
                and all(r['desktopBirth'] > 0 for r in launches), 'reused desktop')
    result = startup.summarize(rows, mode, count)
    require(result == read(folder / 'summary.json'), 'startup summary')
    return result


def guest(folder, lab, full, count):
    rows = [read(folder / f'guest-{i:02}.json') for i in range(count)]
    for data in rows:
        require(uuid.UUID(data['image']).int and uuid.UUID(data['instance']).int, 'guest id')
        sandbox.validate(data, lab, data['image'], full)
        if full:
            require(all(data[case]['exit'] == 0 and data[case]['desktop']['Passed']
                        for case in ('firstWindow', 'nextWindow', 'shells')), 'guest tests')
            require(data['firstWindow']['desktop']['Generation'] == data['first']['desktop']['Generation'],
                    'guest owner change')
    require(len({x['first']['desktop']['Generation'] for x in rows}) == count, 'guest generations')
    result = sandbox.summarize(rows)
    require(result == read(folder / 'summary.json'), 'guest summary')
    return result


def memory(folder, lab):
    run, ready = [read(folder / name) for name in ('run.json', 'window.json')]
    require(run['images'] == programs(lab) and 'birth' in run, 'idle images')
    require(ready['Generation'] and ready['OwnerStartedUtcTicks'] > 0 and
            abs(run['birth']['owner'] - (ready['OwnerStartedUtcTicks'] - 621355968000000000)/1e7) < .01,
            'idle owner birth')
    require(set(run['pids']) == {'owner', 'desktop', 'console', 'shell'} and
            len(set(run['pids'].values())) == 4 and run['pids']['owner'] == ready['OwnerProcessId'], 'idle tree')
    result = idle.analyze(folder)
    require(result == read(folder / 'summary.json'), 'idle summary')
    return result


def frames(folder, candidate, manifests, witness, blocks):
    inputs, generations = set(), set()
    groups = {'lab': [], 'comparison': []}
    previous_end = 0
    for i, mode in enumerate(('lab', 'comparison', 'comparison', 'lab') * blocks, 1):
        case = folder / f'{candidate}-{i:02}-{mode}'
        expected = dict(programs(manifests[mode]), **{'FrameWitness.exe': witness})
        require(expected == read(case / 'images.json'), 'capture images')
        elapsed = []
        result = compositor.analyze(case, elapsed)
        data = read(case / 'paint.json')
        require(result == read(case / 'summary.json') == read(case.with_suffix('.log')), 'frame summary')
        require(data['Frequency'] > 0 and data['CpuRate'] == (500 if mode == 'lab' else 0), 'CPU limit')
        require(data['Instance'] not in inputs and data['Generation'] not in generations, 'duplicate capture')
        require(data['MainTick'] * 10**9 // data['Frequency'] > previous_end, 'ABBA chronology')
        previous_end = data['Samples'][-1]['ReadbackTick'] * 10**9 // data['Frequency']
        inputs.add(data['Instance'])
        generations.add(data['Generation'])
        groups[mode].append((result, elapsed, data))
    return {mode: summarize(cases) for mode, cases in groups.items()}


def summarize(cases):
    elapsed = [t for _, times, _ in cases for t in times]
    samples = [(row, data['Frequency']) for _, _, data in cases for row in data['Samples']]
    stages = {k: stats((row[k]-row['SubmitTick'])*1000/f for row, f in samples)
              for k in ['WriteCompletedTick', 'FrameReadyTick', 'DrawTick', 'ReadbackTick']}
    counts = {k: sum(result['counts'][k] for result, _, _ in cases) for k in cases[0][0]['counts']}
    return dict(composedMs=stats(elapsed), over50=sum(t > 50 for t in elapsed),
                over100=sum(t > 100 for t in elapsed), stages=stages, counts=counts,
                perRunP95=[r['composedMs']['p95'] for r, _, _ in cases],
                totalFrames=sum(r['totalFrames'] for r, _, _ in cases))
