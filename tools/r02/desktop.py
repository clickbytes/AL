"""Run one fixed test mode on the staged native desktop. No keyboard or desktop capture."""
from pathlib import Path
import argparse
import json
import os
import subprocess
import uuid


def exercise(bundle, target, mode):
    if target.exists():
        raise FileExistsError(target.name)
    target.parent.mkdir(parents=True, exist_ok=True)
    env = dict(os.environ, AL_SESSION_INSTANCE=str(uuid.uuid4()))
    exe = bundle / "AL.Desktop.exe"
    code = subprocess.run([exe, '--' + mode, target], env=env, cwd=bundle, timeout=60).returncode
    if code != 0:
        raise RuntimeError(f"{mode} failed ({code})")
    if mode == "preview":
        if target.read_bytes()[:8] != b"\x89PNG\r\n\x1a\n":
            raise ValueError("preview")
    else:
        data = json.loads(target.read_bytes())
        if not data["Passed"]:
            raise ValueError("failed")
        if mode == "probe":
            if {r["Shell"] for r in data["Shells"]} != {"powershell", "cmd"}:
                raise ValueError("shells")
            if len({r["Generation"] for r in data["Shells"]}) != 1:
                raise ValueError("generation")
            if len({r["Session"] for r in data["Shells"]}) != 2:
                raise ValueError("session")
    print(mode, "PASS")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('bundle', type=Path)
    parser.add_argument('target', type=Path)
    parser.add_argument('mode', choices=('self-test', 'probe', 'preview'))
    a = parser.parse_args()
    exercise(a.bundle.resolve(strict=True), a.target.resolve(), a.mode)
