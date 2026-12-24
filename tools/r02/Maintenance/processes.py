"""Tell whether any running process uses an executable from a folder."""
import json
import os
import subprocess

# The bytes are written directly: a redirected PowerShell would encode text in the OEM code page, which replaces letters.
COMMAND = ("$paths = Get-CimInstance Win32_Process -Property ExecutablePath | "
           "Where-Object { $_.ExecutablePath } | ForEach-Object { $_.ExecutablePath } | ConvertTo-Json -Compress; "
           "$bytes = [Text.Encoding]::UTF8.GetBytes([string]$paths); "
           "[Console]::OpenStandardOutput().Write($bytes, 0, $bytes.Length)")


def running_images():
    """Executable paths of every running process. Raises RuntimeError when they cannot be listed."""
    try:
        output = subprocess.run(["powershell.exe", "-NoProfile", "-NonInteractive", "-Command", COMMAND],
                                capture_output=True, timeout=60, check=True).stdout.decode("utf-8").strip()
        data = json.loads(output) if output else []
    except (OSError, subprocess.SubprocessError, ValueError) as error:
        raise RuntimeError(f"cannot list running processes: {error}") from error
    return [data] if isinstance(data, str) else list(data)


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
