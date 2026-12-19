"""Verify a real client update using two distinct sealed Desktop images and an isolated host."""
import json
import os
import shutil
import subprocess
import time
import uuid

from current_release import current_sources, verified_inventory, verified_release
from lifecycle import Identity, cleanup, dump, read_report, require
from publish import digest, seal
from session_runtime import install, HOST, DESKTOP
from verify_publication import check_lab
from .previous import previous_install


def exercise(stage, out, stack, next_stage=None, previous_tools=None, rotate=False):
    root = out / "runtime"
    if previous_tools:
        require(next_stage is not None, "previous tools require an independent second stage")
        manifest = verified_inventory(stage / "app")
        sources = json.loads((stage / "inputs.json").read_bytes())
        def original():
            return previous_install(previous_tools, stage, root, manifest)
    else:
        sources = current_sources(stage / "source")
        release = verified_release(stage, sources)
        require(release, "invalid initial stage")
        manifest = release[1]
        def original():
            return install(stage, root, release)
    lab = verified_inventory(stage / "lab")
    check_lab(manifest, lab, archive=bool(previous_tools))

    def copy_lab_image(name, destination):
        shutil.copyfile(stage / "lab" / name, destination)
        require(digest(destination) == lab[name], f"lab image changed during copy: {name}")

    first = original()
    bundle = first.parent
    for name in ("AL.SessionProbe.exe", "TerminalFixture.exe"):
        copy_lab_image(name, bundle / name)
    env = dict(os.environ, AL_SESSION_INSTANCE=str(uuid.uuid4()))

    def start(executable, *args, environment=env):
        process = subprocess.Popen([executable, *args], env=environment, cwd=executable.parent,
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
        shutil.copytree(stage / "source", update / "source")
        shutil.copyfile(stage / "inputs.json", update / "inputs.json")
        shutil.copyfile(stage / "runtime-build.json", update / "runtime-build.json")
        copy_lab_image("AL.Desktop.Next.exe", update / "app" / DESKTOP)
        seal(update / "app", ["AL.SessionHost", "AL.Desktop"])
    else:
        update = next_stage.resolve(strict=True)
        other = current_sources(update / "source")
        require(other != sources, "expected independent source revisions")
        sources = other
    second_release = verified_release(update, sources)
    require(second_release, "invalid update stage")
    second = install(update, root, second_release)
    require(first != second and digest(first) != digest(second), "different_desktops")
    require((second.parent != bundle) == rotate, "unexpected host generation")
    if rotate:
        # A protocol change installs beside the old generation. Exercise the new
        # owner independently before returning through the original pinned client.
        new_lab = verified_inventory(update / "lab")
        check_lab(second_release[1], new_lab)
        for name in ("AL.SessionProbe.exe", "TerminalFixture.exe"):
            target = second.parent / name
            shutil.copyfile(update / "lab" / name, target)
            require(digest(target) == new_lab[name], "new fixture mismatch")
        other_env = dict(env, AL_SESSION_INSTANCE=str(uuid.uuid4()))
        new_owner = start(second.parent / HOST, environment=other_env)
        time.sleep(.25)
        for mode in ("create", "return"):
            report = out / ("next-" + mode + ".json")
            client = start(second, "--lifecycle", mode, report, environment=other_env)
            observed = read_report(report, client, mode)
            require(client.wait(timeout=10) == 0 and observed["OwnerProcessId"] == new_owner.pid and
                    observed["Generation"] != before["Generation"], "new owner mismatch")
            other_env["AL_TEST_EXPECTED_SESSION"] = observed["Session"]
        require(new_owner.wait(timeout=12) == 0, "new owner idle exit")
    require(original() == first, "original_client_retained")
    pinned.live()
    shell.live()
    time.sleep(2)
    env["AL_TEST_EXPECTED_SESSION"] = before["Session"]
    gui = start(first if rotate else second, "--lifecycle", "return", out / "return.json")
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
         independentStages=next_stage is not None, rotated=rotate, installedHost=digest(bundle / HOST),
         nextCandidateHost=digest(update / "app" / HOST),
         sameShell=True, counterDelta=after["Counter"]-before["Counter"], idleExit=True))
    print("PASS", "separate owners and rollback" if rotate else "shared owner and shell",
          "live ticks, observer, takeover, input ACK and idle exit")
