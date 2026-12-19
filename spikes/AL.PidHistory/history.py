"""Rebuild the fixed history from hashed AL reports. No process access."""
import hashlib
import json
from pathlib import Path
import re
import sys

ROOT = Path(__file__).resolve().parents[2]
MANIFEST = ROOT / "docs/evidence/IT-0008B/pid/sources.json"


def identity(role, pid, created, exit_code):
    if type(pid) is not int or not 0 < pid <= 2**32 - 1:
        raise ValueError(f"{role}: PID")
    if type(created) not in (str, int) or not re.fullmatch(r"[1-9][0-9]{0,18}", str(created)):
        raise ValueError(f"{role}: FILETIME")
    if int(created) > 2**63 - 1:
        raise ValueError(f"{role}: FILETIME overflow")
    if type(exit_code) is not int or exit_code == 259:
        raise ValueError(f"{role}: unconfirmed exit")
    return {"role": role, "pid": pid, "createdFileTime": str(created), "exitCode": exit_code}


def closed_tree(run, denied=False):
    if type(run["activeAfter"]) is not int or run["activeAfter"] != 0:
        raise ValueError("Tree still active")
    if denied and (run["resumed"] is not False or run["childPid"] is not None):
        raise ValueError("Unexpected denied branch")
    for role in (["root"] if denied else ["root", "child"]):
        yield identity("denied" if denied else role, run[role + "Pid"],
                       run[role + "CreatedFileTime"], run[role + "ExitCode"])


def records(report):
    if "beforeCrash" in report:
        if (report["status"] != "PASS" or report["liveBeforeCrash"] is not True
                or report["emergencyStops"] != []):
            raise ValueError("Crash cleanup unconfirmed")
        for role in ["owner", "root", "child"]:
            item = report["beforeCrash"][role]
            yield identity(role, item["pid"], item["createdFileTime"], report[role + "ExitCode"])
    elif "negative" in report:
        yield from closed_tree(report["negative"], denied=True)
        yield from closed_tree(report["positive"])
    else:
        yield from closed_tree(report)


def build():
    entries = []
    seen = set()
    for source in json.loads(MANIFEST.read_bytes()):
        file = (ROOT / source["path"]).resolve(strict=True)
        if not file.is_relative_to(ROOT / "docs/evidence"):
            raise ValueError("Outside evidence")
        raw = file.read_bytes()
        if hashlib.sha256(raw).hexdigest().upper() != source["sha256"]:
            raise ValueError(f"Changed input {source['path']}")
        report = json.loads(raw)
        for record in records(report):
            pair = record["pid"], record["createdFileTime"]
            if pair in seen:
                raise ValueError(f"Duplicate observation {pair}")
            seen.add(pair)
            entries.append(dict(source=source["path"], **record))
    return {"schema": "AL/pid-history/1", "entries": entries}


if __name__ == "__main__":
    payload = build()
    text = json.dumps(payload, indent=2) + "\n"
    with Path(sys.argv[1]).open("x", encoding="utf-8", newline="\n") as output:
        output.write(text)
    entries = payload["entries"]
    pids = {r["pid"] for r in entries}
    print(f"entries={len(entries)} distinctPids={len(pids)}")
    print("repeatPids", sorted(p for p in pids if sum(row["pid"] == p for row in entries) > 1))
