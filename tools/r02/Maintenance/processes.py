"""List running processes, tell whether one uses an executable from a folder, and end those that must go."""
from dataclasses import dataclass
import json
import os
import subprocess

# The bytes are written directly: a redirected PowerShell would encode text in the OEM code page, which replaces letters.
COMMAND = ("$list = Get-CimInstance Win32_Process -Property ProcessId,ParentProcessId,ExecutablePath,CreationDate | "
           "Where-Object { $_.ExecutablePath } | ForEach-Object { [pscustomobject]@{ "
           "pid = [int]$_.ProcessId; parent = [int]$_.ParentProcessId; path = $_.ExecutablePath; "
           "started = $_.CreationDate.ToUniversalTime().Ticks } }; "
           "$bytes = [Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -InputObject @($list) -Compress)); "
           "[Console]::OpenStandardOutput().Write($bytes, 0, $bytes.Length)")

# Each process object ends what it was read from, so a reused ID is not hit.
END = ("Get-Process | Where-Object { $_.Path -and "
       "$_.Path.StartsWith($env:AL_END_UNDER, [StringComparison]::OrdinalIgnoreCase) } | Stop-Process -Force")


def end_under(folder):
    """End every process whose executable lies under `folder`. Raises RuntimeError when that fails."""
    environment = dict(os.environ, AL_END_UNDER=os.path.normpath(str(folder)).rstrip("\\/") + os.sep)
    try:
        subprocess.run(["powershell.exe", "-NoProfile", "-NonInteractive", "-Command", END], env=environment,
                       capture_output=True, timeout=60, check=True)
    except (OSError, subprocess.SubprocessError) as error:
        raise RuntimeError(f"cannot end the processes under {folder}: {error}") from error


# The process object holds a handle from the checks to the end, so a reused ID is never hit.
# CIM reports the start time in microseconds, Windows in ticks of 100 ns.
END_ONE = ("$p = Get-Process -Id $env:AL_END_PID -ErrorAction SilentlyContinue; "
           "if (-not $p) { exit 0 }; $null = $p.Handle; "
           "if ($p.Path -ne $env:AL_END_PATH -or "
           "[Math]::Abs($p.StartTime.ToUniversalTime().Ticks - [long]$env:AL_END_STARTED) -ge 10000) { exit 3 }; "
           "$p.Kill(); if (-not $p.WaitForExit(20000)) { exit 4 }")


@dataclass(frozen=True)
class Process:
    pid: int
    parent: int
    path: str
    started: int  # UTC ticks


def end_process(process):
    """End exactly this process. False: its ID now belongs to another process. Raises RuntimeError on failure."""
    environment = dict(os.environ, AL_END_PID=str(process.pid), AL_END_PATH=process.path,
                       AL_END_STARTED=str(process.started))
    try:
        code = subprocess.run(["powershell.exe", "-NoProfile", "-NonInteractive", "-Command", END_ONE],
                              env=environment, capture_output=True, timeout=60).returncode
    except (OSError, subprocess.SubprocessError) as error:
        raise RuntimeError(f"cannot end process {process.pid}: {error}") from error
    if code not in (0, 3):
        raise RuntimeError(f"cannot end process {process.pid}")
    return code == 0


def running_processes():
    """Every process whose executable can be read. Raises RuntimeError when they cannot be listed."""
    try:
        output = subprocess.run(["powershell.exe", "-NoProfile", "-NonInteractive", "-Command", COMMAND],
                                capture_output=True, timeout=60, check=True).stdout.decode("utf-8").strip()
        return [Process(**entry) for entry in json.loads(output)]
    except (OSError, subprocess.SubprocessError, ValueError, TypeError) as error:
        raise RuntimeError(f"cannot list running processes: {error}") from error


def running_images():
    """Executable paths of every running process. Raises RuntimeError when they cannot be listed."""
    return [process.path for process in running_processes()]


class RunningImages:
    """Lazy lookup. Starting PowerShell costs seconds, so only ask when something may be removed."""

    def __init__(self, provider=running_images):
        self._provider = provider
        self._images = None

    def fresh(self):
        """A new lookup, for a decision that must not rest on an earlier list."""
        return RunningImages(self._provider)

    def using(self, folder):
        if self._images is None:
            self._images = tuple(os.path.normcase(os.path.normpath(path)) for path in self._provider())
        prefix = os.path.normcase(os.path.normpath(str(folder))).rstrip("\\/") + os.sep
        return any(image.startswith(prefix) for image in self._images)
