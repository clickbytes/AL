"""Check reconnection around expiry with only empty, isolated lab owners."""
import argparse
from contextlib import ExitStack
import json
import os
from pathlib import Path
import subprocess
import time
import tempfile
import uuid

from lifecycle import Identity, dump, require, sha


def probe(bundle, env, stack):
    # The auto-launched owner can inherit a copy of the probe's output handle.
    # Measure probe exit directly, without waiting for EOF on inherited pipes.
    with tempfile.TemporaryFile() as output:
        begin = time.monotonic_ns()
        run = subprocess.run([bundle / 'AL.SessionProbe.exe', 'empty'], cwd=bundle,
                             env=env, stdout=output, stderr=subprocess.STDOUT, timeout=16)
        end = time.monotonic_ns()
        output.seek(0)
        data = output.read()
    require(run.returncode == 0, 'probe failed ' + data.decode(errors='replace')[:100])
    info = json.loads(data)
    require(info['Count'] == 0 and uuid.UUID(info['Generation']).int, 'unexpected_session')
    owner = Identity(stack, info['Pid'])
    require(owner.ticks == info['Birth'], 'owner_identity')
    return dict(info, begin=begin, end=end, ms=(end-begin)/1e6), owner


def exercise(bundle, folder, repeats):
    folder.mkdir(parents=True)
    env = dict(os.environ, AL_SESSION_INSTANCE=str(uuid.uuid4()))
    gaps = [4750, 4950, 5000, 5050, 5100, 5150, 5200, 5300] * repeats
    dump(folder / 'plan.json', dict(instance=env['AL_SESSION_INSTANCE'], gaps=gaps,
                                    images={p.name: sha(p) for p in bundle.glob('*.exe')}))
    seen = set()
    with ExitStack() as stack, (folder / 'samples.jsonl').open('x') as out:
        row, owner = probe(bundle, env, stack)
        print(json.dumps(row), file=out, flush=True)
        seen.add(row['Generation'])
        for gap in gaps:
            time.sleep(max(0, gap/1000 - (time.monotonic_ns() - row['end'])/1e9))
            nxt, after = probe(bundle, env, stack)
            same = nxt['Generation'] == row['Generation']
            nxt.update(same=same, waitedMs=(nxt['begin']-row['end'])/1e6)
            print(json.dumps(nxt), file=out, flush=True)
            require(same == ((row['Pid'], row['Birth']) == (nxt['Pid'], nxt['Birth'])), 'reused_generation')
            if not same:
                require(nxt['Generation'] not in seen, 'old_generation')
                seen.add(nxt['Generation'])
                owner.ended()
            row, owner = nxt, after
        time.sleep(2)
        owner.ended()
    require(1 < len(seen) < len(gaps)+1, 'did not cover both cases')
    print('PASS transitions', len(gaps), 'replaced', len(seen)-1, 'last owner exited')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('bundle', type=Path)
    parser.add_argument('folder', type=Path)
    parser.add_argument('--repeats', type=int, default=3)
    args = parser.parse_args()
    exercise(args.bundle.resolve(strict=True), args.folder, args.repeats)
