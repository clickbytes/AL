"""Replay birth identities, clocks, computation progress, and command-specific PTY bytes."""
import base64
import math
import re
from uuid import UUID


STAGES = ("start", "measured", "send-a", "ack-a", "send-b", "ack-b", "detached",
          "released", "send-c", "ack-c", "finished")


def require(ok, message):
    if not ok:
        raise ValueError(message)


def verify_cpu(cpu, stream):
    samples = cpu["samples"]
    require(cpu["workers"] == 4 and len(samples) == 11, "CPU series")
    first, last = samples[0], samples[-1]
    require(first["elapsed100ns"] >= 20_000_000 and
            last["elapsed100ns"] - first["elapsed100ns"] >= 100_000_000 and
            0 < first["counter"] < last["counter"], "CPU duration or progress")

    def usage(a, b):
        wall = b["elapsed100ns"] - a["elapsed100ns"]
        delta = [b[k]-a[k] for k in ("user100ns", "kernel100ns")]
        require(wall > 0 and min(delta) >= 0 and a["counter"] <= b["counter"], "CPU regression")
        return 100 * sum(delta) / wall / 16

    offset = 0
    intervals = []
    for i, sample in enumerate(samples):
        require(sample["active"] == 2, "CPU tree size")
        offset = stream.index(f"AL-COUNT:{sample['counter']}:".encode(), offset)
        if i:
            interval = usage(samples[i-1], sample)
            require(math.isclose(interval, sample["intervalPercent"]), "Interval mismatch")
            intervals.append(interval)
    mean = usage(first, last)
    require(math.isclose(mean, cpu["meanPercent"]), "Mean mismatch")
    return dict(mean=mean, minimum=min(intervals), maximum=max(intervals),
                shortAbove7=sum(v > 7 for v in intervals), status="PASS" if 0 < mean <= 7 else "FAIL")


def validate_step_bytes(stream, points, begin, end):
    rows = {}
    offset = begin
    for i, point in enumerate(points):
        left, right = point["offset"], point["replyEnd"]
        require(offset <= left < right <= end, "Overlapping step offsets")
        keys = ("phase", "attempt", "error", "committed", "reserved", "free", "before", "after")
        row = ("EV:" + ":".join(str(point[k]) for k in keys) + f":WAIT#{i}#").encode()
        require(point["sequence"] == i and row in stream[left:right], "No fresh numbered response")
        rows[i] = (left, row)
        offset = right
    # Redraw of an existing complete row is harmless. Reject conflicting or premature data.
    for match in re.finditer(rb"EV:[a-z]+:[0-9:RC-]+:WAIT#(\d+)#", stream):
        sequence = int(match[1])
        require(sequence in rows and match.start() >= rows[sequence][0] and
                rows[sequence][1] == match[0], "Conflicting or premature response")
    recovered = stream.index(b"EV-RECOVERED-z", offset, end)
    stream.index(b"AL-COUNT:", recovered, end)


def validate_visits(data, stream, checks):
    visits = data["session"]["visits"]
    session_id = visits[0]["receipt"]["observed"]["sessionId"]
    require(UUID(session_id).int > 0, "Empty session ID")
    pids = {k: data[k]["pid"] for k in ("owner", "root", "child")}
    require(len(set(pids.values())) == 3, "Aliased process")
    progress = checks["measured"]["counter"]
    for key, visit in zip("abc", visits, strict=True):
        receipt = visit["receipt"]
        attached = receipt["observed"]
        left, right = checks["send-" + key], checks["ack-" + key]
        stream.index(f"AL-ACK-{key}".encode(), left["offset"], right["offset"])
        require(receipt["key"] == key and receipt["clientPid"] > 0 and
                receipt["clientPid"] not in pids.values() and visit["forcedExit"] == (key == "b")
                and (visit["exitCode"] != 0) == (key == "b"), "Client identity or exit")
        require(attached["sessionId"] == session_id and attached["generation"] == 1 and
                all(attached[k+"Pid"] == pid for k, pid in pids.items()), "Session mismatch")
        require(progress <= attached["counter"] <= left["counter"] <= right["counter"]
                <= visit["counterAfterExit"] < visit["counterWhileDetached"], "Client progress")
        progress = visit["counterWhileDetached"]
        for count in (attached["counter"], visit["counterAfterExit"], progress):
            stream.index(f"AL-COUNT:{count}:".encode())
    require(visits[1]["counterAfterExit"] <= checks["detached"]["counter"]
            < checks["released"]["counter"] <= visits[1]["counterWhileDetached"]
            and progress <= checks["finished"]["counter"], "Detached continuity")
    stream.index(f"AL-COUNT:{progress}:".encode(), checks["ack-c"]["offset"])
    return session_id


def continuity(data):
    stream = base64.b64decode(data["stream"], validate=True)
    records = data["session"]["checks"]
    checks = {}
    time, pos, count = 0, 0, 0
    for stage, record in zip(STAGES, records, strict=True):
        require(record["stage"] == stage and record["active"] == 2 and
                record["rootMember"] and record["childMember"] and
                record["root"] == data["root"] and record["child"] == data["child"], "Tree mismatch")
        require(time <= record["timeUs"] and pos <= record["offset"] <= len(stream) and
                count <= record["counter"], "Checkpoint order")
        time, pos, count = record["timeUs"], record["offset"], record["counter"]
        if count:
            stream.index(f"AL-COUNT:{count}:".encode(), 0, pos)
        checks[stage] = record
    before, after = checks["detached"], checks["released"]
    duration = checks["measured"]["timeUs"] - checks["start"]["timeUs"]
    require(duration * 10 >= data["session"]["cpu"]["samples"][-1]["elapsed100ns"],
            "CPU samples outside monotonic interval")
    points = data["points"]
    require(before["timeUs"] <= points[0]["sendUs"] < points[-1]["endUs"] <= after["timeUs"],
            "Allocation outside detached interval")
    validate_step_bytes(stream, points, before["offset"], after["offset"])
    cpu = verify_cpu(data["session"]["cpu"], stream[checks["start"]["offset"]:checks["measured"]["offset"]])
    session = validate_visits(data, stream, checks)
    return dict(cpu=cpu, sessionId=session, continuity="PASS")
