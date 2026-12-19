"""Observe two default installations in a disposable Windows profile.

Capture before the update, keep the old shell live, save layouts from the new
and then the old window, then compare. Never open a UI or write to a catalog.
"""
import argparse
from contextlib import closing
import hashlib
import json
from pathlib import Path
import sqlite3
import subprocess


def observe(pid):
    script = Path(__file__).with_name("Probes") / "read-generation.ps1"
    output = subprocess.check_output(["pwsh", "-NoProfile", "-NonInteractive", "-File", str(script),
                                      "-HostProcessId", str(pid)], timeout=60)
    owner = json.loads(output)
    db = Path(owner.pop("database")).resolve(strict=True)
    with closing(sqlite3.connect(db.as_uri() + "?mode=ro", uri=True, timeout=5)) as connection:
        connection.execute("PRAGMA query_only=ON")
        rows = connection.execute("SELECT id, created_utc_ticks FROM workspace_snapshots")
        # No shell text, workspace names, snapshot payloads or profile paths in reports.
        snapshots = {hashlib.sha256(key.encode()).hexdigest(): ticks for key, ticks in rows}
    if not snapshots:
        raise ValueError("save at least one layout in each installation")
    return dict(owner=owner, snapshots=snapshots), db


def compare(before, previous, current):
    if before["owner"] != previous["owner"]:
        raise ValueError("old owner, client, or shell changed")
    if previous["owner"]["installation"] == current["owner"]["installation"]:
        raise ValueError("expected separate installations")
    if previous["owner"]["desktop"] == current["owner"]["desktop"]:
        raise ValueError("expected a different desktop release")
    past, old, new = (entry["snapshots"] for entry in (before, previous, current))
    if (past.keys() | old.keys()) & new.keys():
        raise ValueError("a snapshot crossed the installation boundary")
    if not any(key in old and old[key] == stamp for key, stamp in past.items()):
        raise ValueError("no original layout survived")
    if not any(old[key] > max(new.values()) for key in old.keys() - past.keys()):
        raise ValueError("expected a late save from the previous owner after the new layout")
    return dict(reconnectResolved=True, sameProcesses=True, originalLayoutRetained=True,
                lateSaveIsolated=True, oldCount=len(old), newCount=len(new))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("baseline", type=Path)
    choice = parser.add_mutually_exclusive_group(required=True)
    choice.add_argument("--capture", type=int, metavar="OLD_PID")
    choice.add_argument("--compare", type=int, metavar="NEW_PID")
    args = parser.parse_args()
    if args.capture is not None:
        snapshot, _ = observe(args.capture)
        with args.baseline.open("x", encoding="utf-8") as file:
            json.dump(snapshot, file, indent=2)
    else:
        baseline = json.loads(args.baseline.read_bytes())
        previous, old_db = observe(baseline["owner"]["pid"])
        current, new_db = observe(args.compare)
        if old_db.samefile(new_db):
            raise ValueError("both installations use the same catalog")
        print(json.dumps(compare(baseline, previous, current), indent=2))


if __name__ == "__main__":
    main()
