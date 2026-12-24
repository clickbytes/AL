"""One installed host at a time: end the hosts of previous versions, then remove their folders."""
from dataclasses import dataclass
import os
from pathlib import Path
import time

from Maintenance.processes import Process, RunningImages
from Release.cleanup import is_redirected
from .host_fingerprint import HOST
from .removal import REMOVED, remove_rest, uninstall

DESKTOP_PREFIX = "al.desktop."
TERMINAL, CONSOLE = "openconsole.exe", "conhost.exe"
# A terminal's console can outlive its host for a moment.
SETTLE_SECONDS = 15


class Refused(Exception):
    """The update stops and nothing is changed. The message is for the user."""


@dataclass(frozen=True)
class Host:
    process: Process
    terminals: int
    windows: bool


def key(path):
    return os.path.normcase(os.path.normpath(str(path)))


def previous_hosts(processes, root, current, default_owner):
    """Default-instance hosts that run from a runtime folder of this checkout other than `current`."""
    by_folder = {}
    for process in processes:
        path = Path(process.path)
        folder = path.parent
        if path.name.lower() == HOST.lower() and key(folder.parent) == key(root) and folder.name != current:
            by_folder.setdefault(key(folder), []).append(process)
    hosts = []
    for folder, found in by_folder.items():
        if not default_owner(folder):
            continue  # A test instance or another Windows session.
        if len(found) != 1:
            raise Refused("A test instance runs from the folder of a previous version. Close it, then run again.")
        process = found[0]
        # Every terminal has its own console under the host. conhost.exe serves the host itself.
        children = [Path(other.path).name.lower() for other in processes
                    if other.parent == process.pid and other.started >= process.started]
        children = [name for name in children if name != CONSOLE]
        terminals = children.count(TERMINAL) or len(children)
        windows = any(key(Path(other.path).parent) == folder and Path(other.path).name.lower().startswith(DESKTOP_PREFIX)
                      for other in processes)
        hosts.append(Host(process, terminals, windows))
    return hosts


def count(terminals):
    return "1 terminal still runs" if terminals == 1 else f"{terminals} terminals still run"


def require_closed(hosts):
    if any(host.windows for host in hosts):
        raise Refused("AL windows of the previous version are open. Close them, then run again. "
                      "Nothing was changed.")


def end_previous(root, current, *, processes, default_owner, confirm, end):
    """End the hosts of previous versions. `confirm(terminals)` is asked before any terminal would end."""
    def find():
        return previous_hosts(processes(), root, current, default_owner)

    hosts = find()
    require_closed(hosts)
    terminals = sum(host.terminals for host in hosts)
    if terminals and not confirm(terminals):
        raise Refused(f"{count(terminals)} in the previous version. Nothing was changed. "
                      "Run again and answer y, or pass -EndTerminals.")
    changed = "The previous host changed while it was checked. Run again."
    for asked in hosts:
        now = find()
        require_closed(now)
        same = [host for host in now if host.process.pid == asked.process.pid]
        if not same:
            continue  # It has exited.
        if same[0].process != asked.process or same[0].terminals > asked.terminals or not end(asked.process):
            raise Refused(changed)


def remove_previous(root, current, running=None, *, settle=SETTLE_SECONDS):
    """Remove every installed host folder but `current` that no process runs from. Returns those that stay."""
    if not root.is_dir():
        return []
    running = running or RunningImages()
    folders = [path for path in root.iterdir()
               if path.is_dir() and not is_redirected(path) and path.name != current]
    deadline = time.monotonic() + settle
    while True:
        kept = [path for path in folders
                if not (remove_rest(path, running) if path.name.startswith(REMOVED)
                        else uninstall(path, running, lambda host: True))]
        if not kept or time.monotonic() >= deadline:
            return kept
        folders = kept
        time.sleep(0.5)
