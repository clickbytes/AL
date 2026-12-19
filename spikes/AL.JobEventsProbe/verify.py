"""Recompute policy, attribution and allocation observations without launching a probe."""
import base64
import json
from pathlib import Path
import sys

MIB = 1024**2
STEP = 8 * MIB
CAPACITY = 52 * STEP
ORDER = [(384, True), (384, False), (320, False), (320, False),
         (384, False), (384, False), (320, False), (320, True)]


def name(index, limit, control):
    return f"{index:02}-{limit}-{'control' if control else 'limit'}"


def check_tree(data, limit, control):
    if (not data["completed"] or data["failure"] is not None or not data["recovered"]
            or data["activeAfter"] != 0 or (data["rootExitCode"], data["childExitCode"]) != (79, 79)
            or not data["sameProcesses"] or not data["initialTree"] or not data["rootMemberBeforeResume"]
            or data["previousSuspendCount"] != 1 or data["root"]["pid"] == data["child"]["pid"]
            or not all(data[p]["createdFileTime"] for p in ("root", "child"))):
        raise ValueError("Incomplete observation, identity or cleanup")
    if (data["control"] != control or data["limitMiB"] != limit or data["maximum"] != (24 if control else 52)
            or not data["completionKey"] or data["logicalProcessors"] != 16
            or data["pageBytes"] != 4096 or data["availablePhysicalBytes"] < 2 * 1024**3):
        raise ValueError("Unexpected trial settings")
    for policy in (data["beforeResume"], data["afterWork"]):
        if not (policy["hardCap"] and policy["cpuRate"] == 500 and policy["maxProcesses"] == 2
                and policy["killOnClose"] and policy["commitBytes"] == limit * MIB):
            raise ValueError("Unexpected policy")


def check_steps(data):
    points = data["points"]
    control = data["control"]
    n = len(points) - (2 if control else 3)
    if not (n == 24 if control else 2 <= n <= 51):
        raise ValueError("Missing or unexpected allocation count")
    stream = base64.b64decode(data["stream"], validate=True)
    identity = f"AL-CHILD:{data['child']['pid']}:{data['child']['createdFileTime']}:READY".encode()
    pos = stream.index(identity) + len(identity)
    expected = [("reserve", 0, 0, 0, CAPACITY, 0, "-", "-")]
    for i in range(1, n + 1):
        expected.append(("commit", i, 0, i*STEP, CAPACITY-i*STEP, 0, "R", "C"))
    if not control:
        expected.append(("commit", n+1, 1455, n*STEP, CAPACITY-n*STEP, 0, "R", "R"))
    expected.append(("release", n, 0, 0, 0, CAPACITY, "-", "-"))
    prior_us, prior_peak = 0, data["beforeResume"]["peakJobMemoryUsed"]
    for i, (point, fields) in enumerate(zip(points, expected, strict=True)):
        if (point["sequence"] != i or tuple(point[k] for k in (
                "phase", "attempt", "error", "committed", "reserved", "free", "before", "after")) != fields):
            raise ValueError(f"Incorrect address state, operation or error at {i}")
        marker = ("EV:" + ":".join(map(str, fields)) + ":WAIT").encode()
        pos = stream.index(marker, pos) + len(marker)
        if (not prior_us <= point["sendUs"] <= point["responseUs"] <= point["endUs"]
                or prior_peak > point["peakJobMemoryUsed"] or min(point["rootPrivateUsage"],
                                                               point["childPrivateUsage"]) <= 0):
            raise ValueError(f"Inconsistent time or accounting at {i}")
        prior_us, prior_peak = point["endUs"], point["peakJobMemoryUsed"]
    stream.index(b"EV-RECOVERED-z", pos)
    if points[-2]["endUs"] - points[-2]["responseUs"] < 250000:
        raise ValueError("Missing terminal observation window")
    if prior_peak > data["afterWork"]["peakJobMemoryUsed"]:
        raise ValueError("Inconsistent peak")
    return n


def classify_packets(data):
    key, child = data["completionKey"], data["child"]["pid"]
    packets = data["packets"]
    terminal = data["points"][-2]
    registered = {p["processId"] for p in packets if p["stage"] == "startup" and
                  p["code"] == 6 and p["completionKey"] == key}
    seen = registered == {child, data["root"]["pid"]}
    memory = [p for p in packets if p["code"] == 10]
    matched = [p for p in memory if p["completionKey"] == key and p["processId"] == child
               and p["stage"] in ("response", "grace") and p["sequence"] == terminal["sequence"]
               and terminal["sendUs"] <= p["receiptUs"] <= terminal["endUs"]]
    if (any(p["completionKey"] != key for p in packets) or len(matched) != len(memory)
            or (data["control"] and memory)):
        status = "UNEXPECTED"
    elif not seen or not (memory or data["control"]):
        status = "INCONCLUSIVE"
    else:
        status = "EXPECTED"
    return dict(portActive=seen, messages=len(memory), matched=len(matched),
                attribution=status, receiptUs=[p["receiptUs"] for p in matched])


def private(point):
    return point["rootPrivateUsage"] + point["childPrivateUsage"]


def check_run(data, limit, control):
    check_tree(data, limit, control)
    n = check_steps(data)
    packets = classify_packets(data)
    cap = limit * MIB
    points = data["points"]
    terminal, released = points[-2:]
    prior, last = points[n-1:n+1]
    peak = data["afterWork"]["peakJobMemoryUsed"]
    gain = private(last) - private(prior)
    drop = private(terminal) - private(released)
    gap = cap - private(last)
    delta = private(terminal) - private(last)
    allocation = (7*MIB <= gain <= 9*MIB and abs(drop-n*STEP) <= 2*MIB and
                  (peak < cap if control else 0 < gap < STEP and abs(delta) < MIB))
    return dict(limitMiB=limit, control=control, accepted=n, error=terminal["error"],
                privateLast=private(last), privateAtEnd=private(terminal), privateChange=delta,
                gap=gap, lastGain=gain, releaseDrop=drop, peakLast=last["peakJobMemoryUsed"],
                peakAtEnd=terminal["peakJobMemoryUsed"], finalPeak=peak, aboveCap=peak > cap,
                allocationPattern=allocation, **packets)


def summarize(directory):
    manifest = json.loads((directory / "manifest.json").read_bytes())
    rows, keys = [], set()
    for i, (limit, control) in enumerate(ORDER, 1):
        stem = name(i, limit, control)
        data = json.loads((directory / (stem + ".json")).read_bytes())
        if (data["probeSha256"].lower() != manifest["dll"] or (directory / (stem + ".stderr")).exists()
                or int((directory / (stem + ".exit")).read_text()) != 0):
            raise ValueError("Binary mismatch or failed collection")
        if data["completionKey"] in keys:
            raise ValueError("Nonunique completion key")
        keys.add(data["completionKey"])
        rows.append(check_run(data, limit, control))
    diffs = [rows[a]["accepted"]-rows[b]["accepted"] for a, b in ((1, 2), (4, 3), (5, 6))]
    events = {r["attribution"] for r in rows}
    return dict(rows=rows, acceptedDifferences=diffs, allocationPrediction=(
        all(r["allocationPattern"] for r in rows) and all(7 <= x <= 9 for x in diffs)),
        packetPrediction=("NOT_SUPPORTED" if "UNEXPECTED" in events else
                          "INCONCLUSIVE" if "INCONCLUSIVE" in events else "SUPPORTED"),
        aboveCapCount=sum(r["aboveCap"] for r in rows))


if __name__ == "__main__":
    print(json.dumps(summarize(Path(sys.argv[1])), indent=2))
