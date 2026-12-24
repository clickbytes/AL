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
    """The update stops. The message says why and what is left, for the user."""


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


def desktop_of(host):
    """The Desktop that was installed last beside this host. It opens the terminals that still run."""
    clients = [path for path in Path(host.process.path).parent.glob("AL.Desktop.*.exe") if path.is_file()]
    return max(clients, key=lambda path: path.stat().st_mtime, default=None)


def approve_end(root, current, *, processes, default_owner, confirm):
    """The previous hosts that may end. `confirm(terminals)` is asked when terminals would end with them."""
    hosts = previous_hosts(processes(), root, current, default_owner)
    if any(host.windows for host in hosts):
        raise Refused("AL windows of the previous version are open. Close them, then run again. "
                      "Nothing was changed.")
    terminals = sum(host.terminals for host in hosts)
    if terminals and not confirm(terminals):
        ways = [f"\n  {path}" for host in hosts if host.terminals and (path := desktop_of(host))]
        back = "\nTo open these terminals again, start the program of the previous version:" + "".join(ways) if ways else ""
        raise Refused(f"{count(terminals)} in the previous version. Nothing was changed. "
                      f"Run again and answer y, or pass -EndTerminals.{back}")
    return hosts


def end_approved(hosts, root, current, *, processes, default_owner, end):
    """End the hosts that `approve_end` returned, unless one of them is in use again."""
    ended = 0
    for asked in hosts:
        now = previous_hosts(processes(), root, current, default_owner)
        same = [host for host in now if host.process.pid == asked.process.pid]
        if not same:
            continue  # It has exited.
        host = same[0]
        if host.process != asked.process or host.windows or host.terminals > asked.terminals or not end(asked.process):
            before = "" if not ended else " Another previous host has already ended."
            raise Refused("A previous host was used again during the update and still runs." + before +
                          " Close its AL windows, then run again.")
        ended += 1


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
