"""Run a separate, instrumented fixture to localize delays. Never alter the release."""
import argparse
from contextlib import ExitStack
import csv
import json
from pathlib import Path
import shutil
import tempfile

import echo
from lifecycle import dump, require, sha
from metrics import stats
from publish import inventory


def analyze(folder):
    paint = json.loads((folder / 'paint.json').read_bytes())
    run = json.loads((folder / 'run.json').read_bytes())
    with (folder / 'trace.csv').open(encoding='utf-8-sig') as file:
        _, instance, pid, freq = file.readline().strip().split(',')
        require(instance == paint['Instance'] and int(pid) == run['pid']['fixture']
                and int(freq) == paint['Frequency'], 'trace identity')
        rows = [{key: int(value) for key, value in row.items()} for row in csv.DictReader(file)]
    require(len(rows) == 65 and paint['Passed'], 'missing trace')
    result = []
    for i, (row, sample) in enumerate(zip(rows, paint['Samples'], strict=True)):
        start = sample['SubmitTick']
        require(i == row['index'] == sample['Index'] and row['before'] <= row['received'] <= row['written']
                and start <= row['received'] <= sample['FrameReadyTick'], 'trace order')
        def ms(t):
            return round((t - start)*1000/int(freq), 4)
        result.append(dict(index=i, read=ms(row['received']), flushed=ms(row['written']),
                           ready=ms(sample['FrameReadyTick']), pixel=ms(sample['ReadbackTick']),
                           lateRead=row['before'] > start))
    return result


def trial(stage, fixture, out, number):
    mode = ('lab', 'comparison', 'comparison', 'lab')[number % 4]
    bundle = stage / mode
    expected = json.loads((stage / (mode + '.json')).read_bytes())
    require(inventory(bundle) == expected, 'baseline manifest')
    folder = out / f'{number+1:02}-{mode}'
    folder.mkdir()
    with tempfile.TemporaryDirectory(prefix='AL-R02-trace-') as temp:
        sandbox = Path(temp) / 'bundle'
        shutil.copytree(bundle, sandbox)
        shutil.copyfile(fixture, sandbox / 'TerminalFixture.exe')
        (sandbox / 'trace.enabled').touch(exist_ok=False)
        with ExitStack() as stack:
            echo.run(sandbox, folder, stack)
        data = json.loads((folder / 'paint.json').read_bytes())
        require(data['CpuRate'] == (500 if mode == 'lab' else 0), 'cpu')
        shutil.copyfile(sandbox / ('trace-' + data['Instance'] + '.csv'), folder / 'trace.csv')
    rows = analyze(folder)
    summary = {k: stats(row[k] for row in rows) for k in ('read', 'flushed', 'ready', 'pixel')}
    summary['outliers'] = [row for row in rows if row['pixel'] > 100]
    dump(folder / 'summary.json', summary)
    print(number+1, mode, summary['pixel'], len(summary['outliers']), flush=True)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('stage', type=Path)
    parser.add_argument('fixture', type=Path)
    parser.add_argument('out', type=Path)
    args = parser.parse_args()
    args.out.mkdir(parents=True)
    require(args.fixture.name == 'DispatchTrace.exe', 'trace binary')
    print('DispatchTrace', sha(args.fixture), flush=True)
    for i in range(12):
        trial(args.stage.resolve(), args.fixture.resolve(), args.out.resolve(), i)
