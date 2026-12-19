"""An empty lab probe must release redirected output while its fresh owner is alive."""
import argparse
from contextlib import ExitStack
import json
import os
from pathlib import Path
import subprocess
import time
import uuid

from lifecycle import Identity, require, sha


def run(bundle):
    env = dict(os.environ, AL_SESSION_INSTANCE=str(uuid.uuid4()))
    probe = bundle / 'AL.SessionProbe.exe'
    with ExitStack() as stack:
        start = time.monotonic_ns()
        with subprocess.Popen([probe, 'empty'], cwd=bundle, env=env, stdout=subprocess.PIPE,
                              stderr=subprocess.PIPE, stdin=subprocess.DEVNULL) as child:
            # The probe writes just one small JSON line before exiting.
            require(child.wait(timeout=15) == 0, 'empty')
            exit_time = time.monotonic_ns()
            line = child.stdout.readline()
            owner = json.loads(line)
            identity = Identity(stack, owner['Pid'])
            require(owner['Count'] == 0 and identity.ticks == owner['Birth'], 'owner')
            output, error = child.communicate(timeout=10)
            release = time.monotonic_ns()
        require(not output and not error, 'unexpected_output')
        print(json.dumps(dict(owner=owner, instance=env['AL_SESSION_INSTANCE'],
                              probe=sha(probe), host=sha(bundle/'AL.SessionHost.exe'),
                              probeMs=(exit_time-start)/1e6, eofMs=(release-exit_time)/1e6)), flush=True)
        identity.live()
        time.sleep(2)
        identity.ended()
        print('PASS EOF while owner live, then clean idle exit')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('bundle', type=Path)
    run(parser.parse_args().bundle.resolve(strict=True))
