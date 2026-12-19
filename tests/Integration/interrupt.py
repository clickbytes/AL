"""Windows regression test for Ctrl+C while measure waits for stdin."""

import ctypes
import json
import os
from pathlib import Path
import subprocess
import sys
import time


def interrupt_pair(child):
    kernel = ctypes.WinDLL("kernel32", use_last_error=True)
    # Ignore Ctrl+C in this disposable helper only, after spawning the target.
    if not kernel.SetConsoleCtrlHandler(None, True):
        raise ctypes.WinError(ctypes.get_last_error())
    members = (ctypes.c_ulong * 3)()
    count = kernel.GetConsoleProcessList(members, len(members))
    if count != 2 or set(members[:2]) != {os.getpid(), child.pid}:
        raise RuntimeError("Unexpected console membership, refusing to signal")
    if not kernel.GenerateConsoleCtrlEvent(0, 0):  # CTRL_C_EVENT in this console
        raise ctypes.WinError(ctypes.get_last_error())


def probe(executable, case):
    payload = {"empty": b"", "partial": b'{"columns":80,'}[case]
    with subprocess.Popen([executable, "measure"], stdin=subprocess.PIPE,
                          stdout=subprocess.PIPE, stderr=subprocess.PIPE) as child:
        try:
            child.stdin.write(payload)
            child.stdin.flush()
            time.sleep(0.6)
            if child.poll() is not None:
                raise RuntimeError("measure exited before Ctrl+C")
            interrupt_pair(child)
            try:
                code = child.wait(timeout=4)
            except subprocess.TimeoutExpired:
                print(f"FAIL {case} still running 4s after Ctrl+C with stdin open")
                return 1
            stdout = child.stdout.read()
            stderr = child.stderr.read()
            if code != 3 or stdout or json.loads(stderr) != {"error": "cancelled"}:
                print(f"FAIL {case} {code=} {stdout=} {stderr=}")
                return 1
            print(f"PASS {case} cancelled (3) with stdin open")
            return 0
        finally:
            if child.poll() is None:
                child.kill()
                child.wait()


def run_isolated(executable):
    startup = subprocess.STARTUPINFO()
    startup.dwFlags |= subprocess.STARTF_USESHOWWINDOW
    startup.wShowWindow = subprocess.SW_HIDE
    failures = 0
    for case in ("empty", "partial"):
        result = subprocess.run(
            [sys.executable, "-B", __file__, "--helper", executable, case],
            creationflags=subprocess.CREATE_NEW_CONSOLE, startupinfo=startup,
            capture_output=True, timeout=15)
        sys.stdout.buffer.write(result.stdout)
        sys.stderr.buffer.write(result.stderr)
        failures += result.returncode != 0
    return int(failures != 0)


if __name__ == "__main__":
    if len(sys.argv) == 4 and sys.argv[1] == "--helper":
        sys.exit(probe(sys.argv[2], sys.argv[3]))
    if os.name != "nt" or len(sys.argv) != 2:
        sys.exit("Windows usage: python -B tests/Integration/interrupt.py PATH_TO_EXE")
    sys.exit(run_isolated(Path(sys.argv[1]).resolve(strict=True)))
