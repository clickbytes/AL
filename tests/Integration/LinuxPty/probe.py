"""Exercise login-shell selection and a Linux PTY in an isolated container."""

import errno
import fcntl
import os
from pathlib import Path
import pty
import pwd
import select
import signal
import struct
import subprocess
import sys
import termios
import time


def select_shell(login_shell, approved, fallback="/bin/sh"):
    for candidate in (login_shell, fallback):
        path = Path(candidate)
        if path.is_absolute() and candidate in approved and path.is_file() and os.access(path, os.X_OK):
            return candidate
    raise ValueError("no approved executable login shell")


def check_selection():
    approved = {line.strip() for line in Path("/etc/shells").read_text().splitlines() if line.startswith("/")}
    login_shell = pwd.getpwuid(os.getuid()).pw_shell
    selected = select_shell(login_shell, approved)
    assert selected == login_shell and Path(selected).is_absolute()
    for invalid in ("", "sh", "/bin/bash -c", "/bin/false", "/missing-shell"):
        assert select_shell(invalid, approved) == "/bin/sh", invalid
    assert select_shell("/missing-shell", approved | {"/missing-shell"}) == "/bin/sh"
    try:
        select_shell("/missing-shell", set())
    except ValueError:
        pass
    else:
        raise AssertionError("accepted an unapproved fallback")
    print(f"selection PASS account={login_shell} fallback=/bin/sh", flush=True)
    return selected, select_shell("/missing-shell", approved)


def fixture():
    attrs = termios.tcgetattr(0)
    attrs[3] = (attrs[3] | termios.ICANON | termios.ISIG) & ~termios.ECHO
    attrs[6][termios.VINTR] = b"\x03"
    termios.tcsetattr(0, termios.TCSANOW, attrs)
    assert os.tcgetpgrp(0) == os.getpgrp()

    def report_resize(_signum, _frame):
        size = os.get_terminal_size(0)
        os.write(1, f"WINCH {size.columns}x{size.lines}\n".encode())

    def report_interrupt(_signum, _frame):
        os.write(1, b"SIGINT\n")

    signal.signal(signal.SIGWINCH, report_resize)
    signal.signal(signal.SIGINT, report_interrupt)
    worker = subprocess.Popen([sys.executable, "-c", "import time; time.sleep(20)"], start_new_session=True)
    try:
        print(f"READY {worker.pid}", flush=True)
        for line in sys.stdin:
            if line == "exit\n":
                break
            print(f"TEXT {line.rstrip(chr(10))}", flush=True)
    finally:
        worker.terminate()
        worker.wait(timeout=3)
    print("EXIT", flush=True)


def read_line(master, pending):
    deadline = time.monotonic() + 5
    while b"\n" not in pending:
        remaining = max(0, deadline - time.monotonic())
        if not select.select([master], [], [], remaining)[0]:
            raise TimeoutError(f"PTY line incomplete: {pending!r}")
        chunk = os.read(master, 4096)
        if not chunk:
            raise EOFError("PTY closed before the expected line")
        pending.extend(chunk)
    end = pending.index(b"\n") + 1
    line = bytes(pending[:end]).rstrip(b"\r\n").decode("utf-8")
    del pending[:end]
    return line


def check_pty(shell):
    child, master = pty.fork()
    if child == 0:
        os.execv(shell, [shell, "-l", "-c", 'exec "$@"', "pty-fixture", sys.executable, __file__, "--fixture"])

    pending = bytearray()
    reaped = False
    try:
        prefix, worker = read_line(master, pending).split()
        assert prefix == "READY" and Path(f"/proc/{worker}").is_dir()
        os.write(master, "Zażółć gęślą jaźń — 日本語 🌍\n".encode("utf-8"))
        assert read_line(master, pending) == "TEXT Zażółć gęślą jaźń — 日本語 🌍"
        fcntl.ioctl(master, termios.TIOCSWINSZ, struct.pack("HHHH", 37, 91, 0, 0))
        assert read_line(master, pending) == "WINCH 91x37"
        os.write(master, b"\x03")
        assert read_line(master, pending) == "SIGINT"
        os.write(master, b"exit\n")
        assert read_line(master, pending) == "EXIT"
        deadline = time.monotonic() + 5
        while time.monotonic() < deadline:
            waited, status = os.waitpid(child, os.WNOHANG)
            if waited:
                reaped = True
                assert os.waitstatus_to_exitcode(status) == 0
                break
            time.sleep(0.01)
        assert reaped and not Path(f"/proc/{worker}").exists()
        assert select.select([master], [], [], 1)[0], "PTY did not close"
        try:
            assert os.read(master, 1) == b""
        except OSError as error:
            assert error.errno == errno.EIO
        print(f"PTY PASS {shell}: UTF-8, SIGWINCH 91x37, Ctrl+C/SIGINT, exit 0, worker {worker} reaped")
    finally:
        os.close(master)
        if not reaped:
            try:
                os.kill(child, signal.SIGKILL)
            except ProcessLookupError:
                pass
            os.waitpid(child, 0)


if __name__ == "__main__":
    if sys.argv[1:] == ["--fixture"]:
        fixture()
    else:
        for shell in dict.fromkeys(check_selection()):
            check_pty(shell)
