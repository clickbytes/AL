"""Independent replay of group-01 from bytes, packet windows and job readings."""
import base64
import hashlib
import json
from pathlib import Path
import re

if not __debug__:
    raise RuntimeError("Run without -O")

ROOT = Path(__file__).resolve().parents[4]
BASE = Path(__file__).resolve().parent.parent / "group-commit"
RUN = BASE / "group-01"
M = 1024**2
BLOCK, LIMIT, ARENA = 8*M, 384*M, 416*M


def check_inputs():
    manifest = json.loads((RUN / "manifest.json").read_bytes())
    for name, digest in manifest["inputs"].items():
        assert hashlib.sha256((ROOT / name).read_bytes()).hexdigest() == digest, name
    for line in (BASE / "data.sha256").read_text().splitlines():
        digest, name = line.split()
        assert hashlib.sha256((BASE / name).read_bytes()).hexdigest().upper() == digest, name
    print(len(manifest["inputs"]), "manifest inputs")
    return manifest["dll"]


def observe(points, stream):
    markers = re.findall(rb"EV:([a-z]+:\d+:\d+:\d+:\d+:\d+:.:.):WAIT", stream)
    accepted = end = 0
    denied = False
    for i, (marker, p) in enumerate(zip(markers, points, strict=True)):
        phase, attempt, error, committed, reserved, free, before, after = marker.decode().split(":")
        fields = [phase, *map(int, (attempt, error, committed, reserved, free)), before, after]
        assert fields == [p[k] for k in "phase attempt error committed reserved free before after".split()]
        assert p["sequence"] == i and end <= p["sendUs"] <= p["responseUs"] <= p["endUs"]
        end = p["endUs"]
        if i == 0:
            assert fields == ["reserve", 0, 0, 0, ARENA, 0, "-", "-"]
        elif i == len(points)-1:
            assert fields == ["release", accepted, 0, 0, 0, ARENA, "-", "-"]
        else:
            assert not denied and phase == "commit" and int(attempt) == i and before == "R"
            prior = points[i-1]["usage"]["currentBytes"]
            denied = error != "0"
            if denied:
                assert error == "1455" and after == "R" and prior <= LIMIT < prior + BLOCK
            else:
                assert after == "C" and prior + BLOCK <= LIMIT
                accepted += 1
            total = accepted*BLOCK
            assert fields[3:6] == [total, ARENA-total, 0]
    return accepted, denied


def check_job(d, points):
    assert d["completed"] and d["failure"] is None and d["recovered"]
    assert d["activeAfter"] == 0 and d["childExitCode"] == d["rootExitCode"] == 79
    assert d["sameProcesses"] and d["initialTree"] and d["rootMemberBeforeResume"]
    assert d["previousSuspendCount"] == 1 and d["inheritedJob"]
    for j in (d["beforeResume"], d["afterWork"]):
        assert j["killOnClose"] and j["hardCap"] and j["cpuRate"] == 500
        assert j["commitBytes"] == LIMIT and j["maxProcesses"] == 2
    parents = [d["parentBefore"], d["parentAfter"]]
    usage = [d["beforeUsage"], *(p["usage"] for p in parents + points), d["afterUsage"]]
    for u in usage:
        assert u["limitFlags"] & 512 and u["rawLimit"] == LIMIT
        assert u["available"] and u["returned"] == 16 and u["error"] == 0
        assert 0 < u["currentBytes"] <= LIMIT
    for p in parents:
        assert p["privateBytes"] == p["usage"]["currentBytes"]
    for p in points:
        assert p["usage"]["currentBytes"] == p["rootPrivateUsage"] + p["childPrivateUsage"]
        assert p["usage"]["peakBytes"] == p["peakJobMemoryUsed"]
    delta = parents[1]["privateBytes"] - parents[0]["privateBytes"]
    assert abs(delta - (32*M if d["variant"] == "B" else 0)) <= 2*M
    return delta


def check_packets(d, t, denied):
    child = d["child"]["pid"]
    packets = d["packets"]
    assert all(p["completionKey"] == d["completionKey"] for p in packets)
    assert {p["processId"] for p in packets if p["code"] == 6 and p["stage"] == "startup"} == {
        child, d["root"]["pid"]}
    assert t["endUs"] - t["responseUs"] >= 250000
    hits = [p for p in packets if p["code"] == 10]
    assert len(hits) == int(denied)
    for p in hits:
        assert p["sequence"] == t["sequence"] and p["processId"] == child
        assert p["stage"] == "response" and t["responseUs"] <= p["receiptUs"] <= t["endUs"]


def replay(file, dll, variant, control):
    d = json.loads(file.read_bytes())
    assert int(file.with_suffix(".exit").read_text()) == 0 and d["probeSha256"].lower() == dll
    assert d["variant"] == variant and d["control"] == control
    stream = base64.b64decode(d["stream"], validate=True)
    identity = f"AL-CHILD:{d['child']['pid']}:{d['child']['createdFileTime']}:READY".encode()
    markers = [b"AL-PARENT-WARMED", b"AL-PARENT-HELD", identity, b"EV:reserve", b"EV:release", b"EV-RECOVERED-z"]
    offsets = [stream.index(m) for m in markers]
    assert offsets == sorted(offsets)
    points = d["points"]
    n, denied = observe(points, stream)
    assert denied != control and (n == 24 if control else n < 48)
    delta = check_job(d, points)
    check_packets(d, points[-2], denied)
    u = [p["usage"]["currentBytes"] for p in points]
    assert 7*M <= u[n]-u[n-1] <= 9*M and abs(u[-2]-u[n]) < M
    assert abs(u[-2]-u[-1]-n*BLOCK) <= 2*M
    assert n*BLOCK + (32*M if variant == "B" else 0) <= LIMIT
    peak = d["afterWork"]["peakJobMemoryUsed"]
    assert (peak > LIMIT) == denied
    print(file.stem, n, delta, max(u), peak-LIMIT)
    return n, points[0]["rootPrivateUsage"], points[n]["rootPrivateUsage"], u[n], d["completionKey"], len(u)


def main():
    dll = check_inputs()
    rows = []
    for i, v in enumerate("AABBAABB", 1):
        control = i in (1, 8)
        f = RUN / f"{i:02}-{v}-{'control' if control else 'limit'}.json"
        rows.append(replay(f, dll, v, control))
    assert len({r[4] for r in rows}) == 8
    for a, b in ((1, 2), (4, 3), (5, 6), (0, 7)):
        x, y = rows[a], rows[b]
        assert all(28*M <= y[i]-x[i] <= 36*M for i in (1, 2))
        if a:
            assert 3 <= x[0]-y[0] <= 5 and abs(x[3]-y[3]) <= BLOCK
    print(sum(r[5] for r in rows), "points verified")


if __name__ == "__main__":
    main()
