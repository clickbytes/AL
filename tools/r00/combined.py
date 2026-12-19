"""Check the distinct CPU, session continuity, and memory observations in one tree."""
import base64
import json
from pathlib import Path
import sys
from validation import check_refusal


def check_session(d):
    visits = d["visits"]
    seen = set()
    stream = base64.b64decode(d["stream"], validate=True)
    offset = 0
    for marker in (b"AL-ACK-a", b"AL-ACK-b", b"AL-STEP:0:0:WAIT", b"AL-STEP:1455:",
                   b":1455:DONE", b"AL-COUNT:", b"AL-ACK-c", b"AL-COUNT:"):
        offset = stream.index(marker, offset) + len(marker)
    progress = 0
    for visit, key in zip(visits, "abc", strict=True):
        observed = visit["receipt"]["observed"]
        if (visit["receipt"]["key"] != key or visit["forcedExit"] != (key == "b")
                or (visit["exitCode"] != 0) != (key == "b")):
            raise ValueError("Unexpected client exit or key")
        if not progress <= observed["counter"] <= visit["counterAfterExit"] < visit["counterWhileDetached"]:
            raise ValueError("Counter did not advance")
        progress = visit["counterWhileDetached"]
        if (observed["rootPid"], observed["childPid"]) != (d["rootPid"], d["childPid"]):
            raise ValueError("Wrong process")
        seen.add((observed["ownerPid"], observed["sessionId"], observed["generation"]))
    if len(seen) != 1 or (d["rootExitCode"], d["childExitCode"]) != (79, 79):
        raise ValueError("Owner changed or stop failed")


def verify(path):
    d = json.loads(path.read_bytes())
    if d["mode"] != "combined" or d["status"] != "FAIL":
        raise ValueError("Expected the combined run with the recorded peak discrepancy")
    check_refusal(d)
    check_session(d)
    samples = d["cpu"]["samples"]
    first, last = samples[0], samples[-1]
    wall = last["elapsed100ns"] - first["elapsed100ns"]
    work = sum(last[k] - first[k] for k in ("kernel100ns", "user100ns"))
    pct = work * 100 / wall / d["logicalProcessors"]
    if (wall < 100_000_000 or first["elapsed100ns"] < 20_000_000 or not 0 < pct <= 7
            or last["counter"] <= first["counter"] or any(s["active"] != 2 for s in samples)
            or abs(pct - d["cpu"]["meanPercent"]) > 1e-8):
        raise ValueError("Invalid CPU measurements")
    a, b = d["diagnostic"]["points"][-2:]
    delta = sum(b[k] - a[k] for k in ("rootPrivateUsage", "childPrivateUsage"))
    print(f"{path.name} CPU {pct:.3f}% SESS PASS GOV-03 FAIL peak {b['peakJobMemoryUsed']} private delta {delta}")


if __name__ == "__main__":
    for number in ("01", "02", "03"):
        verify(Path(sys.argv[1]) / (number + ".json"))
