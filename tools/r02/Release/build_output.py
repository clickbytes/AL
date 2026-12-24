"""Stream dotnet publish diagnostics while preserving the R02 audit log."""
import os
from pathlib import Path
from queue import Empty, Queue
import subprocess
from threading import Thread
from time import monotonic

from .process_tree import ProcessTree


SERIAL_MSBUILD_ARGS = ("--disable-build-servers", "-m:1")


class PublishError(RuntimeError):
    pass


def _read_lines(stream, messages):
    try:
        with stream:
            for line in stream:
                messages.put(line)
    except OSError as error:
        messages.put(error)
    finally:
        messages.put(None)


def _attempt(args, source, label, path, timeout=360):
    stage = str(path.parent)
    home = str(Path.home())

    def redact(line):
        return line.replace(stage, "<stage>").replace(stage.replace("\\", "/"), "<stage>").replace(
            home, "%USERPROFILE%").replace(home.replace("\\", "/"), "%USERPROFILE%")

    print(f"publish {label}  |  {path}", flush=True)
    started = monotonic()
    task_host_error = False
    with path.open("w", encoding="utf-8", buffering=1) as log:
        print(redact(subprocess.list2cmdline(args)), file=log)
        # Avalonia.BuildServices must not need a writable user profile for publication.
        environment = dict(os.environ, AVALONIA_TELEMETRY_OPTOUT="1")
        process = subprocess.Popen(args, cwd=source, env=environment, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                                   text=True, encoding="utf-8", errors="replace")
        tree = ProcessTree(process)
        completed = False
        try:
            # Windows pipe reads can block throughout native code generation.
            # Keep the deadline and progress messages on the calling thread.
            messages = Queue()
            Thread(target=_read_lines, args=(process.stdout, messages), daemon=True).start()
            deadline = started + timeout
            while True:
                remaining = deadline - monotonic()
                if remaining <= 0:
                    raise subprocess.TimeoutExpired(args, timeout)
                try:
                    line = messages.get(timeout=min(10, remaining))
                except Empty:
                    print(f"  {label} still publishing ({monotonic() - started:.0f}s)", flush=True)
                    continue
                if line is None:
                    break
                if isinstance(line, OSError):
                    raise line
                task_host_error |= "MSB4216" in line
                log.write(redact(line))
                print(line.rstrip("\n"), flush=True)
            code = process.wait(timeout=max(0, deadline - monotonic()))
            completed = True
        except subprocess.TimeoutExpired:
            message = f"{label} timed out after {timeout}s"
            print(message, file=log)
            raise PublishError(f"{message}. Log: {path}") from None
        finally:
            # Compiler and linker children would go on writing, also when the direct process has already ended.
            if not completed:
                tree.end()
            tree.close()
        print(f"\nExit {code}", file=log)
    print(f"  {label} exited with code {code} ({monotonic() - started:.1f}s)", flush=True)
    return code, task_host_error


def _serial_msbuild(args):
    return [*args, *(option for option in SERIAL_MSBUILD_ARGS if option not in args)]


def run_publish(args, source, out, label, *, retry_task_host=False, disable_build_servers=False):
    path = out / (label + ".log")
    command = _serial_msbuild(args) if disable_build_servers else list(args)
    code, task_host_error = _attempt(command, source, label, path)
    if code and task_host_error and retry_task_host:
        first = out / (label + ".first.log")
        path.rename(first)
        print(f"MSB4216. Retrying once with a serial MSBuild command. First log: {first}",
              flush=True)
        code, _ = _attempt(_serial_msbuild(command), source, label, path)
    if code:
        raise PublishError(f"{label} failed (exit {code}). Log: {path}")
