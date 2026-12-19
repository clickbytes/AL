"""Verify isolated Desktop and owner lifetimes on Windows. Requires psutil."""
import argparse
from contextlib import ExitStack
import ctypes as c
from ctypes import wintypes as w
import hashlib
import json
import os
from pathlib import Path
import subprocess
import time
import uuid

import psutil


def require(condition, label):
    if not condition:
        raise RuntimeError(label)


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def dump(path, obj):
    with path.open('x', encoding='utf-8') as stream:
        json.dump(obj, stream, indent=2)
        stream.write('\n')


kernel = c.WinDLL("kernel32", use_last_error=True)
kernel.OpenProcess.argtypes = [w.DWORD, w.BOOL, w.DWORD]
kernel.OpenProcess.restype = w.HANDLE
kernel.GetProcessTimes.argtypes = [w.HANDLE] + [c.POINTER(c.c_uint64)] * 4
kernel.CloseHandle.argtypes = [w.HANDLE]
kernel.WaitForSingleObject.argtypes = [w.HANDLE, w.DWORD]
kernel.WaitForSingleObject.restype = w.DWORD


class Identity:
    """Hold only synchronization and limited-query access to a live Windows process."""
    def __init__(self, stack, pid):
        self.pid = pid
        self.handle = kernel.OpenProcess(0x00101000, False, pid)
        if not self.handle:
            raise c.WinError(c.get_last_error())
        stack.callback(kernel.CloseHandle, self.handle)
        times = [c.c_uint64() for _ in range(4)]
        if not kernel.GetProcessTimes(self.handle, *(c.byref(x) for x in times)):
            raise c.WinError(c.get_last_error())
        self.ticks = times[0].value + 504911232000000000
        self.live()

    def live(self):
        require(kernel.WaitForSingleObject(self.handle, 0) == 258, "unexpected_exit")

    def ended(self):
        require(kernel.WaitForSingleObject(self.handle, 5000) == 0, "still_running")


def cleanup(child):
    if child.poll() is None:
        child.kill()  # only ever receives a Popen owned by this invocation
        child.wait(timeout=10)


def read_report(path, gui, mode):
    end = time.monotonic() + 40
    while time.monotonic() < end:
        try:
            value = json.loads(path.read_bytes())
        except (FileNotFoundError, PermissionError, json.JSONDecodeError):
            require(gui.poll() is None, "gui_exit_without_report")
            time.sleep(.05)
            continue
        require(value["Mode"] == mode and value["Passed"] is True, value.get("Error", "failed"))
        require(value["DrawMilliseconds"] > 0 and value["Counter"] > 0, "missing_draw")
        return value
    raise TimeoutError("no_report")


def exercise(bundle, out, mode, seconds, stack, *, instance=None):
    env = dict(os.environ, AL_SESSION_INSTANCE=str(instance or uuid.uuid4()))
    desktop = 'AL.Desktop.exe'
    second = 'AL.Desktop.Next.exe' if mode == 'update' else desktop
    images = {p.name: sha(p) for p in bundle.glob('*.exe')}
    if mode == 'update':
        require(images[desktop] != images[second], "same_client")
    result = dict(mode=mode, images=images, seconds=seconds, instance=env["AL_SESSION_INSTANCE"])
    dump(out / 'start.json', result)

    def launch(image, *args):
        process = subprocess.Popen([bundle / image, *args], env=env, cwd=bundle,
                                   creationflags=subprocess.CREATE_NO_WINDOW,
                                   stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL,
                                   stderr=subprocess.DEVNULL)
        stack.callback(cleanup, process)
        return process

    def start_host():
        host = launch("AL.SessionHost.exe")
        identity = Identity(stack, host.pid)
        time.sleep(.2)
        identity.live()
        return host, identity

    owner, pinned = start_host()
    command = 'hold' if mode == 'crash' else 'create'
    gui = launch(desktop, '--lifecycle', command, out / 'first.json')
    before = read_report(out / 'first.json', gui, command)
    require(before["OwnerProcessId"] == owner.pid and before["OwnerStartedUtcTicks"] == pinned.ticks,
            "different_owner")
    require(uuid.UUID(before["Session"]).int and uuid.UUID(before["Generation"]).int, "id")
    shell = Identity(stack, before['ProcessId'])
    require(shell.ticks == before['StartedUtcTicks'], "birth")
    root = psutil.Process(shell.pid)
    require(root.name().lower() == 'cmd.exe' and root.ppid() == owner.pid, "shell_tree")
    children = [p for p in root.children() if p.name() == 'TerminalFixture.exe']
    require(len(children) == 1 and Path(children[0].exe()).samefile(bundle / 'TerminalFixture.exe'),
            "fixture_tree")
    fixture = Identity(stack, children[0].pid)
    backends = [p for p in psutil.Process(owner.pid).children()
                if p.name().casefold() == "openconsole.exe"]
    require(len(backends) == 1 and Path(backends[0].exe()).samefile(bundle / "x64/OpenConsole.exe"),
            "backend_tree")
    backend = Identity(stack, backends[0].pid)
    result.update(backendPid=backend.pid, backendBirth=backend.ticks,
                  backendSha256=sha(bundle / "x64/OpenConsole.exe"))
    result.update(fixturePid=fixture.pid, fixtureBirth=fixture.ticks)
    if mode == 'crash':
        require(gui.poll() is None, "hold_exit")
        cleanup(gui)
        require(gui.returncode != 0, "no_crash")
    else:
        require(gui.wait(timeout=10) == 0, "desktop_exit")
    result['firstExit'] = gui.returncode

    start = time.monotonic()
    result['detachedNs'] = time.monotonic_ns()
    with (out / 'absence.jsonl').open('x') as log:
        process = psutil.Process(owner.pid)
        while True:
            for live in (shell, fixture, pinned, backend):
                live.live()
            elapsed = time.monotonic() - start
            row = dict(seconds=round(elapsed, 4), handles=process.num_handles(),
                       private=process.memory_info().private)
            print(json.dumps(row), file=log, flush=True)
            if elapsed >= seconds:
                break
            time.sleep(min(seconds-elapsed, 10))
    result['absent'] = elapsed
    if mode == 'owner':
        cleanup(owner)
        require(owner.returncode != 0, "missing_owner_crash")
        pinned.ended()
        result['lostOwnerNs'] = time.monotonic_ns()
        shell.ended()
        fixture.ended()
        owner, pinned = start_host()
        probe = subprocess.run([bundle / 'AL.SessionProbe.exe', 'empty'], cwd=bundle,
                               env=env, capture_output=True, timeout=20)
        require(probe.returncode == 0, 'replacement_probe')
        fresh = json.loads(probe.stdout)
        require(fresh["Count"] == 0 and uuid.UUID(fresh["Generation"]) != uuid.UUID(before["Generation"]),
                'adoption')
        require(fresh['Pid'] == owner.pid and fresh['Birth'] == pinned.ticks, 'replacement_identity')
        result["replacement"] = fresh
    else:
        env["AL_TEST_EXPECTED_SESSION"] = before["Session"]
        result['reconnectNs'] = time.monotonic_ns()
        gui = launch(second, '--lifecycle', 'return', out / 'return.json')
        after = read_report(out / 'return.json', gui, 'return')
        require(gui.wait(timeout=10) == 0, "return_exit")
        for key in ("Generation", "Session", "ProcessId", "StartedUtcTicks",
                    "OwnerProcessId", "OwnerStartedUtcTicks"):
            require(after[key] == before[key], "changed_" + key)
        for key in ("Counter", "Offset", "Epoch"):
            require(after[key] > before[key], "no_progress_" + key)
        result["delta"] = after["Counter"] - before["Counter"]
        require(result["delta"] >= seconds * 2, "stalled_counter")
        shell.ended()
        fixture.ended()
    require(owner.wait(timeout=12) == 0, "owner_exit")
    pinned.ended()
    backend.ended()
    result.update(passed=True, shellExit=True, fixtureExit=True, backendExit=True, idleExit=True)
    dump(out / 'result.json', result)
    print(mode, "PASS", round(elapsed, 2), "ticks", result.get('delta'))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("bundle", type=Path)
    parser.add_argument("out", type=Path)
    parser.add_argument("mode", choices=("normal", "crash", "update", "owner"))
    parser.add_argument("--seconds", type=int, default=6)
    a = parser.parse_args()
    require(4 <= a.seconds <= 5400, "seconds")
    a.out.mkdir(parents=True)
    with ExitStack() as stack:
        exercise(a.bundle.resolve(strict=True), a.out.resolve(), a.mode, a.seconds, stack)


if __name__ == "__main__":
    main()
