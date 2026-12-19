"""Audit one series without executing any probe or modifying evidence."""
import base64
from hashlib import sha256
import json
from pathlib import Path
import sys

from continuity import continuity, require
from accounting import cross_check

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
GROUP = HERE.parent / "AL.GroupCommitProbe"
sys.path.insert(0, str(GROUP))
from verify import LIMIT, check_run, verdict

ORDER = ["startup-stop", "control", "limit", "limit", "limit"]
PLAN = ROOT / "docs/evidence/IT-0008C/combined"


def frozen_inputs():
    lines = (PLAN / "revised.sha256").read_text().splitlines()
    return {path: expected for expected, path in (line.split("  ", 1) for line in lines)}


def digest(path):
    return sha256(path.read_bytes()).hexdigest()


def validate_admission(d):
    policy, usage = d["beforeResume"], d["beforeUsage"]
    require(d["rootMemberBeforeResume"] and d["activeBeforeResume"] == 1
            and d["owner"] == d["ownerAtStop"] and d["completionKey"] > 0
            and policy["hardCap"] and policy["cpuRate"] == 500 and policy["maxProcesses"] == 2
            and policy["killOnClose"] and policy["commitBytes"] == LIMIT
            and usage["limitFlags"] & 0x200 and usage["rawLimit"] == LIMIT
            and d["rootExitCode"] == 79 and d["activeAfter"] == 0, "Admission or cleanup")
    for identity in (d["root"], d["owner"]):
        require(identity["pid"] > 0 and int(identity["createdFileTime"]) > 0, "Missing identity")


def memory(data, control):
    row = check_run(data, "A", control)
    missing, row["usageDifferences"] = cross_check(data)
    for checkpoint in data["session"]["checks"]:
        sample = checkpoint["usage"]
        require(sample["limitFlags"] & 0x200 and sample["rawLimit"] == LIMIT,
                "Limit lost during session")
        current = sample["currentBytes"]
        if not (sample["available"] and sample["returned"] == 16 and sample["error"] == 0
                and type(current) is int and current > 0):
            missing = True
        root, child = checkpoint["rootPrivateUsage"], checkpoint["childPrivateUsage"]
        require(min(root, child) > 0, "Missing private usage")
        if root + child > LIMIT or (current is not None and current > LIMIT):
            row["observedExcess"] = True
    decision = verdict([row], [])
    if decision == "PASS" and missing:
        decision = "INCONCLUSIVE"
    historical = "FAIL" if row["aboveCap"] else ("CONTROL" if control else "PASS")
    return dict(v2=decision, historical=historical, **row)


def audit(d, mode, exit_code):
    require(d["mode"] == mode, "Wrong mode")
    validate_admission(d)
    if mode == "startup-stop":
        require(exit_code == 1 and not d["completed"] and d["failure"] == "Injected failure before resume"
                and d["points"] == [] and d["recovered"] is False
                and all(d[key] is None for key in ("previousSuspendCount", "child", "childExitCode",
                        "session", "parentBefore", "parentAfter", "initialTree", "sameProcesses",
                        "afterWork", "afterUsage"))
                and b"AL-" not in base64.b64decode(d["stream"], validate=True)
                and all(p["completionKey"] == d["completionKey"] and
                        (p["code"] != 6 or p["processId"] == d["root"]["pid"]) for p in d["packets"])
                and d["root"]["pid"] != d["owner"]["pid"], "Startup failure not isolated")
        return dict(startupCleanup="PASS")
    require(exit_code == 0, "Collection failed")
    return dict(mode=mode, **continuity(d), memory=memory(d, mode == "control"))


def replay(path):
    manifest = json.loads((path / "manifest.json").read_bytes())
    require(manifest["order"] == ORDER, "Unexpected run order")
    require(manifest["inputs"] == frozen_inputs(), "Stale source manifest")
    for relative, expected in manifest["inputs"].items():
        source = (ROOT / relative).resolve()
        require(source.is_relative_to(ROOT) and digest(source) == expected, f"Changed input {relative}")
    owners, keys, sessions, results = set(), set(), set(), []
    for i, mode in enumerate(ORDER):
        stem = path / f"{i:02}-{mode}"
        d = json.loads(stem.with_suffix(".json").read_bytes())
        exit_code = int(stem.with_suffix(".exit").read_text())
        require(not stem.with_suffix(".stderr").exists() and d["probeSha256"].lower() == manifest["dll"],
                "Unexpected diagnostics or assembly")
        row = audit(d, mode, exit_code)
        owner = (d["owner"]["pid"], d["owner"]["createdFileTime"])
        require(owner not in owners and d["completionKey"] not in keys, "Reused owner or completion key")
        owners.add(owner)
        keys.add(d["completionKey"])
        if "sessionId" in row:
            require(row["sessionId"] not in sessions, "Reused session")
            sessions.add(row["sessionId"])
        results.append(row)
    return results


if __name__ == "__main__":
    directory = Path(sys.argv[1])
    files = {"manifest.json", "summary.json"} | {
        f"{i:02}-{mode}.{ext}" for i, mode in enumerate(ORDER) for ext in ("json", "exit")}
    for entry in (directory / "data.sha256").read_text().splitlines():
        expected, file = entry.split("  ", 1)
        require(file in files and digest(directory / file) == expected, f"Changed data {file}")
        files.remove(file)
    require(not files, "Missing hashes")
    rows = replay(directory)
    require(rows == json.loads((directory / "summary.json").read_bytes()), "Summary differs")
    for row in rows:
        if "memory" not in row:
            print(row)
            continue
        m = row["memory"]
        print(row["mode"], round(row["cpu"]["mean"], 3), row["cpu"]["status"], row["continuity"],
              m["accepted"], m["v2"], m["historical"], m["finalPeak"])
