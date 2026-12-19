"""Read the six recorded trials. No executable is launched by this module."""
import base64
import json
from pathlib import Path
import sys

MIB = 1024**2
CAP = 384 * MIB
STEP = 8 * MIB
TOTAL = 52 * STEP
ORDER = "ABBAAB"
MEMORY_FAILURE = "Memory refusal or peak does not establish a job boundary"


def check_tree(data, code):
    if (data["activeAfter"] != 0 or data["rootExitCode"] != 79 or data["childExitCode"] != 79
            or not data["sameProcesses"] or not data["rootMemberBeforeResume"]
            or data["previousSuspendCount"] != 1 or not data["childMember"]
            or data["rootPid"] == data["childPid"] or data["activeWithChild"] != 2
            or not data["rootCreatedFileTime"] or not data["childCreatedFileTime"]):
        raise ValueError("Process identity or cleanup unconfirmed")
    for policy in (data["beforeResume"], data["afterWork"]):
        if not (policy["hardCap"] and policy["cpuRate"] == 500 and policy["maxProcesses"] == 2
                and policy["killOnClose"] and policy["commitBytes"] == CAP):
            raise ValueError("Unexpected job settings")
    if data["mode"] != "memory-detail" or data["availablePhysicalBytes"] < 2 * 1024**3:
        raise ValueError("Unexpected mode or insufficient headroom")
    result = code, data["status"], data["failure"]
    if result not in ((0, "PASS", None), (1, "FAIL", MEMORY_FAILURE)):
        raise ValueError(f"Unexpected probe result: {result}")


def check_pages(data, variant):
    diagnostic = data["diagnostic"]
    points = diagnostic["points"]
    if diagnostic["variant"] != variant or diagnostic["pageBytes"] != 4096:
        raise ValueError("Unexpected variant or page size")
    if points[1]["phase"] != "prepared" or points[1]["error"]:
        raise ValueError(f"Reservation/prepare failure: {points[1]}")
    memory = data["memory"]
    n = memory["successfulChunks"]
    if not (2 <= n <= 51 and memory["chunkBytes"] == STEP and len(points) == n + 4
            and memory["firstError"] == 1455 and memory["requestedBytes"] == (n + 1) * STEP):
        raise ValueError("Missing or unexpected refusal")

    stream = base64.b64decode(data["stream"], validate=True)
    identity = f"AL-CHILD:{data['childPid']}:{data['childCreatedFileTime']}:READY".encode()
    pos = stream.index(identity) + len(identity)
    expected = [("initial", 0, 0), ("prepared", 0, 0)]
    expected.extend(("allocate", i, 0) for i in range(1, n + 1))
    expected.extend([("allocate", n + 1, 1455), ("released", n, 0)])
    peak = 0
    for point, (phase, attempt, error) in zip(points, expected, strict=True):
        committed = min(attempt, n) * STEP if phase == "allocate" else 0
        reserved = TOTAL - committed if variant == "B" and phase in ("prepared", "allocate") else 0
        free = (n * STEP if variant == "A" else TOTAL) if phase == "released" else 0
        observation = tuple(point[k] for k in ("phase", "attempt", "error", "committed", "reserved", "free"))
        if observation != (phase, attempt, error, committed, reserved, free):
            raise ValueError(f"Unexpected page state at {phase} {attempt}: {observation}")
        marker = f"RS:{variant}:{phase}:{attempt}:{error}:{committed}:{reserved}:{free}:WAIT".encode()
        pos = stream.index(marker, pos) + len(marker)
        if (point["peakJobMemoryUsed"] < peak or point["childPrivateUsage"] <= 0
                or point["rootPrivateUsage"] <= 0):
            raise ValueError(f"Invalid accounting at {phase} {attempt}")
        peak = point["peakJobMemoryUsed"]
    stream.index(f"AL-MEM:{n}:1455:DONE".encode(), pos)
    if not peak <= memory["peakJobMemoryUsed"] <= data["afterWork"]["peakJobMemoryUsed"]:
        raise ValueError("Non-monotone peak after release")
    return n, points


def private(point):
    return point["rootPrivateUsage"] + point["childPrivateUsage"]


def check_run(data, code, variant):
    check_tree(data, code)
    n, points = check_pages(data, variant)
    pre, last, denial, released = points[-4:]
    gain = private(last) - private(pre)
    drop = private(denial) - private(released)
    jump = denial["peakJobMemoryUsed"] - last["peakJobMemoryUsed"]
    delta = private(denial) - private(last)
    after = data["afterWork"]["peakJobMemoryUsed"]
    if after > CAP and data["status"] != "FAIL":
        raise ValueError("Unexpected acceptance of a peak above the limit")
    return dict(variant=variant, accepted=n, preparePrivateDelta=private(points[1])-private(points[0]),
                preparePeakDelta=points[1]["peakJobMemoryUsed"]-points[0]["peakJobMemoryUsed"],
                lastSuccessPrivateGain=gain, peakAtRefusal=denial["peakJobMemoryUsed"],
                refusalPeakJump=jump, refusalPrivateDelta=delta, releasePrivateDrop=drop,
                releasedBytes=released["free"], finalPeak=after, probeStatus=data["status"],
                aboveCap=after > CAP, comparable=7*MIB <= gain <= 9*MIB and abs(drop-n*STEP) <= 2*MIB,
                predicted=7*MIB <= jump <= 9*MIB and abs(delta) < MIB)


def summarize(directory):
    manifest = json.loads((directory / "manifest.json").read_bytes())
    rows = []
    for i, variant in enumerate(ORDER, 1):
        stem = f"{i:02}-{variant}"
        data = json.loads((directory / (stem + ".json")).read_bytes())
        if data["probeSha256"].lower() != manifest["dll"]:
            raise ValueError("Binary mismatch")
        if (directory / (stem + ".stderr")).exists():
            raise ValueError("Unexpected stderr")
        code = int((directory / (stem + ".exit")).read_text())
        rows.append(check_run(data, code, variant))
    differences = [rows[a]["refusalPeakJump"]-rows[b]["refusalPeakJump"] for a, b in ((0, 1), (3, 2), (4, 5))]
    decision = "INCONCLUSIVE"
    if all(r["comparable"] for r in rows):
        ok = all(r["predicted"] for r in rows) and all(abs(d) < MIB for d in differences)
        decision = "SUPPORTED" if ok else "NOT_SUPPORTED"
    return dict(rows=rows, jumpDifferenceAminusB=differences, hypothesis=decision,
                aboveCapCount=sum(r["aboveCap"] for r in rows))


if __name__ == "__main__":
    print(json.dumps(summarize(Path(sys.argv[1])), indent=2))
