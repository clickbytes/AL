"""Launch a dedicated test window and match compositor colors against GUI input times."""
import argparse
import csv
import json
import os
from pathlib import Path
import subprocess
import time
import uuid

from lifecycle import cleanup, dump, require, sha
from metrics import paint_stats, stats


def measure(bundle, witness, out):
    env = dict(os.environ, AL_SESSION_INSTANCE=str(uuid.uuid4()))
    images = {p.relative_to(bundle).as_posix(): sha(p) for p in bundle.rglob("*.exe")}
    images['FrameWitness.exe'] = sha(witness)
    dump(out / 'images.json', images)
    with subprocess.Popen([bundle / 'AL.SessionHost.exe'], cwd=bundle, env=env,
                          creationflags=subprocess.CREATE_NO_WINDOW) as owner:
        try:
            time.sleep(.25)
            require(owner.poll() is None, "no_host")
            with (out / 'frames.csv').open('xb') as log:
                code = subprocess.run([witness, out / 'paint.json'], cwd=bundle,
                                      env=env, stdout=log, timeout=85).returncode
            require(code == 0, f"capture_exit_{code}")
            require(owner.wait(timeout=12) == 0, 'owner_exit')
        finally:
            cleanup(owner)
    summary = analyze(out)
    require(summary['instance'] == env['AL_SESSION_INSTANCE'], "instance")
    dump(out / 'summary.json', summary)
    print(json.dumps(summary))


def analyze(out, latencies=None):
    data = json.loads((out / 'paint.json').read_bytes())
    summary = paint_stats(data)
    with (out / 'frames.csv').open() as stream:
        signature, pid, instance = stream.readline().strip().split(',')
        require(signature == 'identity' and int(pid) == data['ProcessId'] and
                uuid.UUID(instance) == uuid.UUID(data['Instance']), 'identity')
        frames = [{k: int(v) for k, v in row.items()} for row in csv.DictReader(stream)]
    require(len(frames) >= 65, "capture_count")
    require(data['CpuRate'] in (0, 500), "cpu_rate")
    require(all(row['frame'] == i for i, row in enumerate(frames, 1)), "frame_sequence")
    require(all(b['qpc100ns'] > a['qpc100ns'] for a, b in zip(frames, frames[1:])), "timestamp")
    freq = data['Frequency']
    # Each marker has a unique seven-bit identity. When a loaded application
    # falls behind, a correct frame can be presented after the next keypress.
    sequence = [f['marker'] for f in frames if f['marker'] != -1]
    require(sequence == sorted(sequence) and set(sequence) == set(range(65)), 'marker_sequence')
    latency = []
    matches = []
    for i, sample in enumerate(data['Samples']):
        color, previous = ('red', 'green') if i % 2 == 0 else ('green', 'red')
        require(sample['ExpectedRgb'] == (0xc50f1f if i % 2 == 0 else 0x13a10e), 'marker_color')
        start = sample['SubmitTick'] * 10**7 / freq
        frame = next((f for f in frames if f['marker'] == i and
                      f[color] >= 100 and not f[previous]), None)
        require(frame is not None, f"no_frame_{i}")
        require(frame['qpc100ns'] >= sample['ReadbackTick'] * 10**7 / freq, f"before_draw_{i}")
        latency.append((frame['qpc100ns'] - start) / 10000)
        matches.append(frame['frame'])
    summary.update(composedMs=stats(latency), totalFrames=len(frames), matchedFrames=matches,
                   cpuRate=data['CpuRate'], pid=data['ProcessId'], instance=data['Instance'])
    if latencies is not None:
        latencies.extend(latency)
    return summary


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("bundle", type=Path)
    parser.add_argument("witness", type=Path)
    parser.add_argument("out", type=Path)
    args = parser.parse_args()
    args.out.mkdir(parents=True)
    measure(args.bundle.resolve(strict=True), args.witness.resolve(strict=True), args.out.resolve())
