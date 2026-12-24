"""Run git, gh, pwsh and Python. Callers take `run` as an argument, so that a test can replace it."""
import ctypes
import os
import subprocess
from typing import NamedTuple


class Result(NamedTuple):
    code: int
    output: str
    error: str = ""


def run(arguments, cwd=None, log=None):
    """Return the exit code and output. With `log`, both streams go to that file, which a left-over child cannot block."""
    environment = dict(os.environ, GIT_TERMINAL_PROMPT="0", GH_PROMPT_DISABLED="1")
    # Without a console, as under the scheduled task, every child would open a window of its own.
    hidden = os.name == "nt" and not ctypes.windll.kernel32.GetConsoleWindow()
    options = dict(cwd=cwd, env=environment, stdin=subprocess.DEVNULL,
                   creationflags=subprocess.CREATE_NO_WINDOW if hidden else 0)
    try:
        if log:
            with open(log, "wb") as stream:
                code = subprocess.run(arguments, stdout=stream, stderr=subprocess.STDOUT, **options).returncode
            with open(log, "rb") as stream:
                return Result(code, stream.read().decode("utf-8", "replace"))
        done = subprocess.run(arguments, capture_output=True, **options)
    except OSError as error:
        return Result(127, "", f"{arguments[0]}: {error.strerror}")
    return Result(done.returncode, done.stdout.decode("utf-8", "replace"), done.stderr.decode("utf-8", "replace"))


def git(run, repository, *arguments):
    return run(["git", "-c", "safe.directory=*", "-C", str(repository), *arguments])
