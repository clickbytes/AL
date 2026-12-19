"""Exercise replacement after natural CMD exits in private copies of a pair of AOT owners."""
import argparse
from contextlib import ExitStack
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import uuid

from lifecycle import Identity, cleanup
from publish import GUI, HOST, PROBE, inventory, require, seal, write


def run(app, probe, out, stack):
    out.mkdir()
    temp = Path(stack.enter_context(tempfile.TemporaryDirectory(prefix='AL-R02-capacity-')))
    lab = temp / 'lab'
    shutil.copytree(app, lab)
    require(inventory(lab) == json.loads((app.parent / 'app.json').read_bytes()), 'app manifest')
    shutil.copyfile(probe, lab / (PROBE + '.exe'))
    (lab / 'reap.enabled').touch(exist_ok=False)
    seal(lab, [HOST, GUI, PROBE])
    write(out / 'images.json', inventory(lab))
    env = dict(os.environ, AL_SESSION_INSTANCE=str(uuid.uuid4()))
    owner = subprocess.Popen([lab / (HOST + '.exe')], env=env, cwd=lab, creationflags=subprocess.CREATE_NO_WINDOW)
    stack.callback(cleanup, owner)
    handle = Identity(stack, owner.pid)
    with (out / 'result.log').open('xb') as log:
        process = subprocess.run([lab / (PROBE + '.exe')], env=env, cwd=lab,
                                 stdout=log, stderr=subprocess.STDOUT, timeout=60)
    require(process.returncode == 0, 'capacity probe exit ' + str(process.returncode))
    lines = (out / 'result.log').read_text().splitlines()
    require(lines[0].startswith(f'owner {owner.pid} {handle.ticks} ') and
            lines[-1] == 'PASS fresh replies and twelve process exits', 'capacity result')
    require(owner.wait(timeout=12) == 0, 'owner exit')
    handle.ended()
    print(out.name, lines[-2], 'owner exit 0', flush=True)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('stage', type=Path)
    parser.add_argument('probe', type=Path)
    parser.add_argument('out', type=Path)
    args = parser.parse_args()
    args.out.mkdir(parents=True)
    for index, variant in enumerate('ABBA', 1):
        with ExitStack() as cleanup_stack:
            run(args.stage / variant / 'app', args.probe, args.out / f'{index}-{variant}', cleanup_stack)
