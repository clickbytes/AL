"""Verify a real client update using two distinct sealed Desktop images and an isolated host."""
from contextlib import ExitStack
from pathlib import Path
import argparse
import os
import shutil
import subprocess
import time
import uuid

from current_release import current_sources, verified_release
from lifecycle import Identity, cleanup, dump, read_report, require
from publish import digest, seal
from session_runtime import install, HOST, DESKTOP


def exercise(stage, out, stack, next_stage=None):
    root = out / "runtime"
    sources = current_sources(stage / "source")
    release = verified_release(stage, sources)
    require(release, "invalid initial stage")
    first = install(stage, root, release)
    bundle = first.parent
    for name in ("AL.SessionProbe.exe", "TerminalFixture.exe"):
        shutil.copyfile(stage / "lab" / name, bundle / name)
    env = dict(os.environ, AL_SESSION_INSTANCE=str(uuid.uuid4()))

    def start(executable, *args):
        process = subprocess.Popen([executable, *args], env=env, cwd=bundle,
                                   creationflags=subprocess.CREATE_NO_WINDOW,
                                   stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        stack.callback(cleanup, process)
        return process

    owner = start(bundle / HOST)
    pinned = Identity(stack, owner.pid)
    time.sleep(.25)
    pinned.live()
    gui = start(first, "--lifecycle", "create", out / "first.json")
    before = read_report(out / "first.json", gui, "create")
    require(gui.wait(timeout=10) == 0 and before["OwnerProcessId"] == owner.pid, "first_owner")
    shell = Identity(stack, before["ProcessId"])
    require(shell.ticks == before["StartedUtcTicks"], "shell_birth")
    # Stage a different published build after Desktop exits, while its fixture is ticking.
    if next_stage is None:
        update = out / "next"
        shutil.copytree(stage / "app", update / "app")
        shutil.copyfile(stage / "inputs.json", update / "inputs.json")
        shutil.copyfile(stage / "runtime-build.json", update / "runtime-build.json")
        shutil.copyfile(stage / "lab" / "AL.Desktop.Next.exe", update / "app" / DESKTOP)
        seal(update / "app", ["AL.SessionHost", "AL.Desktop"])
    else:
        update = next_stage.resolve(strict=True)
        other = current_sources(update / "source")
        require(other != sources, "expected independent source revisions")
        sources = other
    second_release = verified_release(update, sources)
    require(second_release, "invalid update stage")
    second = install(update, root, second_release)
    require(second.parent == bundle and first != second and digest(first) != digest(second), "different_desktops")
    require(install(stage, root, release) == first, "original_client_retained")
    pinned.live()
    shell.live()
    time.sleep(2)
    env["AL_TEST_EXPECTED_SESSION"] = before["Session"]
    gui = start(second, "--lifecycle", "return", out / "return.json")
    after = read_report(out / "return.json", gui, "return")
    require(gui.wait(timeout=10) == 0, "return_exit")
    for key in ("Generation", "Session", "ProcessId", "StartedUtcTicks", "OwnerProcessId", "OwnerStartedUtcTicks"):
        require(after[key] == before[key], "changed_" + key)
    for key in ("Counter", "Offset", "Epoch"):
        require(after[key] > before[key], "no_progress_" + key)
    shell.ended()
    require(owner.wait(timeout=12) == 0, "host_idle_exit")
    pinned.ended()
    dump(out / "result.json", dict(first=digest(first), second=digest(second), sameOwner=True,
         independentStages=next_stage is not None, installedHost=digest(bundle / HOST),
         nextCandidateHost=digest(update / "app" / HOST),
         sameShell=True, counterDelta=after["Counter"]-before["Counter"], idleExit=True))
    print("PASS two installed Desktop builds, one owner and shell, live ticks, observer, takeover, input ACK and idle exit")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("stage", type=Path)
    parser.add_argument("out", type=Path)
    parser.add_argument("--next-stage", type=Path)
    args = parser.parse_args()
    args.out.mkdir(parents=True)
    with ExitStack() as stack:
        exercise(args.stage.resolve(strict=True), args.out.resolve(), stack, args.next_stage)
