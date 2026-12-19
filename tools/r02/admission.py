"""Confirm that an unlisted test client cannot pair with the local session owner."""
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import time
import uuid

from lifecycle import cleanup, require, sha


def check(lab, out, case):
    env = dict(os.environ, AL_SESSION_INSTANCE=str(uuid.uuid4()))
    root = out / case
    shutil.copytree(lab, root)
    pin = root / 'session.images'
    lines = pin.read_text().splitlines()
    probe = 'AL.SessionProbe.exe'
    require(any(line.endswith(' ' + probe) for line in lines), "probe_pin_missing")
    if case == "unregistered":
        lines = [line for line in lines if not line.endswith(' ' + probe)]
    elif case == "different-build":
        lines = [("0" * 64 + " " + probe) if line.endswith(' ' + probe) else line for line in lines]
    elif case == "missing-console":
        (root / "x64/OpenConsole.exe").rename(root / "x64/OpenConsole.held")
    pin.write_text("\n".join(lines)+"\n")
    with subprocess.Popen([root / 'AL.SessionHost.exe'], cwd=root, env=env,
                          creationflags=subprocess.CREATE_NO_WINDOW) as owner:
        try:
            time.sleep(.25)
            require(owner.poll() is None, "no_owner")
            def attempt(command):
                return subprocess.run([root / probe, command], cwd=root, env=env, capture_output=True, timeout=15)

            result = attempt('channels' if case == "missing-console" else "empty")
            if case in ("unregistered", "different-build"):
                require(result.returncode == 1 and not result.stdout and
                        result.stderr.strip() in (b'IOException', b'EndOfStreamException'), 'unexpected_refusal')
            elif case == 'missing-console':
                require(result.returncode == 1 and b'response_console_unavailable' in result.stderr, 'missing_backend')
                after = attempt('empty')
                require(after.returncode == 0 and json.loads(after.stdout)['Count'] == 0, 'residual_session')
            else:
                require(result.returncode == 0 and json.loads(result.stdout)['Count'] == 0, 'allowed')
            require(owner.wait(timeout=12) == 0, 'owner_exit')
            print(case, result.returncode, result.stderr.decode().strip().splitlines()[:2], "PASS")
        finally:
            cleanup(owner)


if __name__ == '__main__':
    source = Path(sys.argv[1]).resolve(strict=True)
    print("inventory", sha(source / 'session.images'))
    with tempfile.TemporaryDirectory() as work:
        for mode in ('unregistered', 'different-build', 'missing-console', 'allowed'):
            check(source, Path(work), mode)
