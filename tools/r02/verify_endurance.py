"""Recompute the IT-0011 detached session observations from individual records."""
import hashlib
import json
from pathlib import Path
import uuid

from verify_lifetime import trend
from verify_sessions import (BACKEND, IMAGES, lines, positive, read, require,
                             verify_absence, verify_lifecycle)


def quiet(root, duration):
    folder = root / 'lifecycle' / ('rc06-quiet-' + ('short' if duration == 6 else 'long'))
    inventory = read(folder / 'images.json')
    expected = read(root / 'build/rc06/app.json')
    expected['AL.SessionProbe.exe'] = read(root / 'lifecycle/rc06-quiet-short/images.json')['AL.SessionProbe.exe']
    expected['quiet.enabled'] = hashlib.sha256(b'').hexdigest()
    pins = ''.join(expected[name] + ' ' + name + '\r\n'
                   for name in ('AL.SessionHost.exe', 'AL.Desktop.exe', 'AL.SessionProbe.exe'))
    expected['session.images'] = hashlib.sha256(pins.encode()).hexdigest()
    require(inventory == expected, 'quiet deployment')
    first = read(folder / 'create.json')
    last = read(folder / 'resume.json')
    keys = ('generation', 'session', 'owner', 'birth', 'shell', 'started')
    require(all(uuid.UUID(first[k]).int for k in keys[:2]) and
            all(positive(first[k]) for k in keys[2:]) and first['owner'] != first['shell'] and
            all(first[k] == last[k] for k in keys), 'quiet process identities')
    require(0 < first['epoch'] < last['epoch'] and
            0 <= first['before'] < first['after'] == last['before'] < last['after'], 'quiet progress')
    samples = lines(folder / 'absence.jsonl')
    end = json.loads(samples[-1])['seconds']
    require(duration <= end < duration + 15, 'quiet duration')
    verify_absence(folder, duration, end)
    require(lines(folder.with_suffix('.log')) == [
        f"PASS quiet {duration} {first['after']} {last['after']} and both exits"
    ], 'quiet exit')
    return dict(seconds=end, offset=first['after'], resumed=last['after'], samples=len(samples))


def active(root, candidate, mode, seconds):
    folder = root / 'lifecycle' / f'{candidate}-{mode}-endurance'
    lab = read(root / 'build' / candidate / 'lab.json')
    images = {key: lab[key] for key in IMAGES}
    old = candidate == 'rc02'
    verify_lifecycle(folder, mode, images, lab[BACKEND], legacy=old, legacy_return=old)
    result = read(folder / 'result.json')
    before, after = (read(folder / name) for name in ('first.json', 'return.json'))
    delta = after['Offset'] - before['Offset']
    require(result['seconds'] == seconds and delta > 65536, 'duration or offset')
    values = trend(folder, seconds)
    start, end = values['first5'], values['last5']
    prev, final = values['quarters'][-2:]
    return dict(seconds=result['absent'], counter=result['delta'], offsetChange=delta,
                samples=len(lines(folder / 'absence.jsonl')), trend=values,
                investigate=end[0]-start[0] > 16 or end[1]-start[1] > 16,
                stable=abs(final[0]-prev[0]) <= 1 and abs(final[1]-prev[1]) <= 4)


def compare(root):
    crash = active(root, 'rc02', 'crash', 5400)
    update = active(root, 'rc06', 'update', 3600)
    idle = quiet(root, 2400)
    idle['trend'] = trend(root / 'lifecycle/rc06-quiet-long', 2400)
    def growth(case):
        samples = case['trend']['windows']
        return samples[7][0] - samples[0][0]
    return dict(rc02=crash, rc06=update, quiet=idle, quietGrowth=growth(idle),
                activeGrowth=growth(update), checkIdle=growth(idle) > growth(update)/2)


if __name__ == '__main__':
    print(json.dumps(compare(Path(__file__).resolve().parents[2] / 'docs/evidence/IT-0011'), indent=2))
