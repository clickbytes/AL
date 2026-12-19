"""Cross-check launch, expiry and detached sessions against R02 lab fingerprints."""
import json
from pathlib import Path
import statistics

import isolation
import uuid

from verify_sessions import IMAGES, BACKEND, lines, read, require, verify_lifecycle


def verify_activation(root, candidate, images):
    log = lines(root / 'lifecycle' / (candidate + '-launch.log'))
    require(len(log) == 2 and log[1] == 'PASS EOF while owner live, then clean idle exit', 'EOF')
    data = json.loads(log[0])
    require(data['probe'] == images['AL.SessionProbe.exe'] and
            data['host'] == images['AL.SessionHost.exe'], 'activation images')
    require(data['owner']['Count'] == 0 and uuid.UUID(data['owner']['Generation']).int and
            data['owner']['Pid'] > 0 and data['owner']['Birth'] > 0 and uuid.UUID(data['instance']).int
            and 0 <= data['eofMs'] < 5000 and data['probeMs'] > 0, 'activation')


def verify_expiry(folder, images):
    plan = read(folder / 'plan.json')
    require(plan['images'] == images and uuid.UUID(plan['instance']).int, 'expiry images')
    require(plan['gaps'] == [4750, 4950, 5000, 5050, 5100, 5150, 5200, 5300] * 3, 'expiry plan')
    rows = [json.loads(line) for line in lines(folder / 'samples.jsonl')]
    require(len(rows) == len(plan['gaps']) + 1, 'expiry count')
    owners = set()
    generations = set()
    for i, row in enumerate(rows):
        generation = uuid.UUID(row['Generation'])
        owner = (row['Pid'], row['Birth'])
        require(generation.int and min(owner) > 0 and row['Count'] == 0 and row['end'] > row['begin'] and
                row['ms'] == (row['end'] - row['begin'])/1e6, 'expiry values')
        if i:
            prev = rows[i-1]
            require(row['waitedMs'] == (row['begin'] - prev['end'])/1e6 and
                    row['waitedMs'] >= plan['gaps'][i-1] - 1, 'expiry wait')
            require(row['same'] is (generation == uuid.UUID(prev['Generation'])) and
                    row['same'] is (owner == (prev['Pid'], prev['Birth'])) and
                    row['same'] is (owner in owners) and row['same'] is (generation in generations), 'expiry identity')
        owners.add(owner)
        generations.add(generation)
    replaced = len(owners) - 1
    require(0 < replaced < len(rows)-1 and lines(folder.with_suffix('.log')) ==
            [f'PASS transitions {len(rows)-1} replaced {replaced} last owner exited'], 'expiry coverage')
    return replaced


def trend(folder, seconds):
    rows = [json.loads(line) for line in lines(folder / 'absence.jsonl')]
    require(0 <= rows[0]['seconds'] < 1 and rows[-1]['seconds'] >= seconds and
            all(0 < b['seconds'] - a['seconds'] < 15 for a, b in zip(rows, rows[1:])), 'sampling')
    def medians(low, high):
        sample = [r for r in rows if low <= r['seconds'] < high]
        require(len(sample) >= (high-low)//10-1, 'incomplete interval')
        return [statistics.median(r['private'] for r in sample)/2**20,
                statistics.median(r['handles'] for r in sample)]
    require(seconds >= 300 and seconds % 300 == 0, 'five-minute windows')
    windows = [medians(i, i+300) for i in range(0, seconds, 300)]
    return dict(quarters=[medians(i, i+900) for i in range(0, seconds-899, 900)],
                first5=windows[0], last5=windows[-1], windows=windows,
                peaks=[max(r['private'] for r in rows)/2**20, max(r['handles'] for r in rows)])


def verify(root: Path, candidate: str, endurance=False):
    lab = read(root / 'build' / candidate / 'lab.json')
    images = {key: lab[key] for key in IMAGES}
    verify_activation(root, candidate, images)
    replaced = verify_expiry(root / 'lifecycle' / (candidate + '-expiry'), images)
    print('expiry checked, replaced', replaced, 'of 24')
    instances, generations = set(), set()
    for i, modes in enumerate(isolation.PAIRS, 1):
        case = root / 'lifecycle' / (candidate + '-isolation') / f'{i:02}'
        instances.add(isolation.verify(case, modes))
        for side in ('left', 'right'):
            require(read(case / side / 'result.json')['images'] == images, 'isolated images')
            generations.add(read(case / side / 'first.json')['Generation'])
    require(len(instances) == 8 and len(generations) == 16, 'isolation')
    if endurance:
        folder = root / 'lifecycle' / (candidate + '-update-endurance')
        verify_lifecycle(folder, 'update', images, lab[BACKEND])
        require(read(folder / 'result.json')['seconds'] == 3600, 'duration')
        require(read(folder / 'return.json')['Offset'] - read(folder / 'first.json')['Offset'] > 65536, 'offset')
        print('endurance', json.dumps(trend(folder, 3600)))
