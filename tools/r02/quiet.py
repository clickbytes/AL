"""Observe a detached idle CMD in an isolated test directory with no other shell workload."""
import argparse
from contextlib import ExitStack
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import time
import uuid

import psutil

from lifecycle import Identity, cleanup, dump, require
from publish import inventory, seal, HOST, GUI, PROBE


def exercise(app, probe, out, seconds, stack):
    env = dict(os.environ, AL_SESSION_INSTANCE=str(uuid.uuid4()))
    base = Path(stack.enter_context(tempfile.TemporaryDirectory(prefix='AL-R02-quiet-')))
    lab = base / 'quiet'
    shutil.copytree(app, lab)
    require(inventory(lab) == json.loads((app.parent / 'app.json').read_bytes()), 'app')
    shutil.copyfile(probe, lab / 'AL.SessionProbe.exe')
    (lab / 'quiet.enabled').touch(exist_ok=False)
    seal(lab, [HOST, GUI, PROBE])
    dump(out / 'images.json', inventory(lab))
    owner = subprocess.Popen([lab / 'AL.SessionHost.exe'], cwd=lab, env=env,
                             creationflags=subprocess.CREATE_NO_WINDOW)
    stack.callback(cleanup, owner)
    pinned = Identity(stack, owner.pid)
    time.sleep(.25)

    def visit(step):
        p = subprocess.run([lab / 'AL.SessionProbe.exe', step], env=env, cwd=lab,
                           stdout=subprocess.PIPE, timeout=20, check=True)
        words = p.stdout.decode().split()
        report = dict(generation=str(uuid.UUID(words[0])), session=str(uuid.UUID(words[3])),
                      owner=int(words[1]), birth=int(words[2]), shell=int(words[4]), started=int(words[5]),
                      epoch=int(words[6]), before=int(words[7]), after=int(words[8]))
        dump(out / (step + '.json'), report)
        require(report['owner'] == owner.pid and report['birth'] == pinned.ticks and
                report['after'] > report['before'], 'owner or reply')
        return report

    before = visit('create')
    shell = Identity(stack, before['shell'])
    require(shell.ticks == before['started'], 'shell identity')
    process = psutil.Process(owner.pid)
    start = time.monotonic()
    with (out / 'absence.jsonl').open('x') as output:
        while True:
            pinned.live()
            shell.live()
            elapsed = time.monotonic() - start
            print(json.dumps(dict(seconds=round(elapsed, 4), handles=process.num_handles(),
                                  private=process.memory_info().private)), file=output, flush=True)
            if elapsed >= seconds:
                break
            time.sleep(min(seconds-elapsed, 10))
    after = visit('resume')
    shell.ended()
    require(owner.wait(timeout=12) == 0, 'idle owner')
    pinned.ended()
    require(all(before[k] == after[k] for k in ('generation','session','owner','birth','shell','started'))
            and before['epoch'] < after['epoch'], 'identity')
    require(before['after'] == after['before'], 'output during absence')
    print('PASS quiet', seconds, before['after'], after['after'], 'and both exits')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('app', type=Path)
    parser.add_argument('probe', type=Path)
    parser.add_argument('out', type=Path)
    parser.add_argument('--seconds', type=int, choices=[6, 2400], default=2400)
    a = parser.parse_args()
    a.out.mkdir(parents=True)
    with ExitStack() as stack:
        exercise(a.app.resolve(strict=True), a.probe.resolve(strict=True), a.out.resolve(), a.seconds, stack)
