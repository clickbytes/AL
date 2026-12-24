"""Launch a synthetic session probe with a fresh owner. Never connect to a user's session."""
import argparse
from hashlib import sha256
import os
from pathlib import Path
import subprocess
import tempfile
import time
import uuid

from Release.cleanup import remove_tree


def run(bundle, mode):
    """The host gets a temporary profile, so its shells do not write to the history of the person who runs this."""
    profile = Path(tempfile.mkdtemp(prefix="al-probe-profile-"))
    roaming = profile / "AppData" / "Roaming"
    roaming.mkdir(parents=True)
    env = dict(os.environ, AL_SESSION_INSTANCE=str(uuid.uuid4()), USERPROFILE=str(profile), APPDATA=str(roaming))
    code = None
    try:
        code = run_owner(bundle, mode, env)
    finally:
        if code != 0:
            print(f"Retained shell profile: {profile}", flush=True)
        elif not remove_tree(profile):
            print(f"warning: could not remove {profile}", flush=True)
    return code


def run_owner(bundle, mode, env):
    if mode == "extensions-default":
        env.pop("AL_ENABLE_EXPERIMENTAL_EXTENSIONS", None)
    for image in sorted(bundle.glob("*.exe")):
        print(sha256(image.read_bytes()).hexdigest(), image.name, flush=True)
    with subprocess.Popen([bundle / 'AL.SessionHost.exe'], cwd=bundle, env=env,
                          creationflags=subprocess.CREATE_NO_WINDOW) as host:
        try:
            time.sleep(.25)
            if host.poll() is not None:
                raise RuntimeError("no owner")
            done = subprocess.run([bundle / 'AL.SessionProbe.exe', mode], cwd=bundle, env=env, timeout=100)
            if done.returncode != 0:
                return done.returncode
            status = host.wait(timeout=12)
            print("owner exit", status)
            return status
        finally:
            if host.poll() is None:
                host.kill()
                host.wait(timeout=10)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("bundle", type=Path)
    parser.add_argument("mode", choices=("ownership", "continuity", "terminal", "empty", "channels", "ssh-loopback", "listing",
                                         "extensions-default"))
    args = parser.parse_args()
    raise SystemExit(run(args.bundle.resolve(strict=True), args.mode))
