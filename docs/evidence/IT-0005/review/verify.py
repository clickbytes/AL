"""Independent checks for recorded IT-0005 evidence. A valid FAIL remains a FAIL."""
import base64
import json
from pathlib import Path
from statistics import median

ROOT = Path(__file__).resolve().parents[1]
CAP = 384 * 1024**2


def report(path, mode):
    d = json.loads((ROOT / path).read_text(encoding="utf-8-sig"))
    assert d["mode"] == mode and d["activeWithChild"] == 2 and d["activeAfter"] == 0
    assert d["rootMemberBeforeResume"] and d["childMember"]
    if mode == "memory":  # Original binary raised before secondary checks.
        assert d["sameProcesses"] is None and d["afterWork"] is None
    else:
        assert d["sameProcesses"] and d["afterWork"]
    assert d["rootExitCode"] == d["childExitCode"] == 79
    for settings in [d["beforeResume"]] + ([d["afterWork"]] if mode != "memory" else []):
        assert settings["commitBytes"] == CAP and settings["hardCap"] and settings["killOnClose"]
        assert settings["cpuRate"] == (1500 if mode == "cpu15" else 500)
    return d


def session(d):
    assert d["status"] == "PASS"
    visits = d["visits"]
    assert [v["forcedExit"] for v in visits] == [False, True, False]
    stream = base64.b64decode(d["stream"], validate=True)
    identity = set()
    for visit, key in zip(visits, "abc", strict=True):
        assert (visit["exitCode"] != 0) == visit["forcedExit"]
        receipt = visit["receipt"]
        obs = receipt["observed"]
        assert obs["rootPid"] == d["rootPid"] and obs["childPid"] == d["childPid"]
        assert receipt["key"] == key and f"AL-ACK-{key}".encode() in stream
        assert visit["counterWhileDetached"] > visit["counterAfterExit"] >= obs["counter"]
        identity.add((obs["ownerPid"], obs["sessionId"], obs["generation"]))
    assert len(identity) == 1


def cpu(d, rate):
    assert d["status"] == "PASS"
    samples = d["cpu"]["samples"]
    assert all(s["active"] == 2 for s in samples)
    first, last = samples[0], samples[-1]
    wall = last["elapsed100ns"] - first["elapsed100ns"]
    assert first["elapsed100ns"] >= 20_000_000 and wall >= 100_000_000
    used = sum(last[k] - first[k] for k in ("user100ns", "kernel100ns"))
    pct = 100 * used / (d["logicalProcessors"] * wall)
    assert abs(pct - d["cpu"]["meanPercent"]) < 1e-8
    assert last["counter"] > first["counter"] and 0 < pct <= rate + 2
    return pct


def memory(d):
    m = d["memory"]
    assert d["status"] == "FAIL" and m["firstError"] == 1455 and m["peakJobMemoryUsed"] > CAP
    if d.get("diagnostic"):
        points = d["diagnostic"]["points"]
        a, b = points[-2:]
        assert a["attempt"] == m["successfulChunks"] and a["error"] == 0
        assert b["attempt"] == a["attempt"] + 1 and b["error"] == m["firstError"]
        assert 7 * 1024**2 <= b["peakJobMemoryUsed"] - a["peakJobMemoryUsed"] <= 9 * 1024**2
        assert abs(sum(b[k] - a[k] for k in ("rootPrivateUsage", "childPrivateUsage"))) < 1024**2


if __name__ == "__main__":
    if not __debug__:
        raise RuntimeError("Run without -O")
    for path in ["al/run-02/02-session.json", "review/session.json"]:
        session(report(path, "session"))
    for run in ("01", "02"):
        memory(report(f"al/run-{run}/01-memory.json", "memory"))
        memory(report(f"al/detail-01/{run}.json", "memory-detail"))
    memory(report("review/memory-detail.json", "memory-detail"))
    rates = {5: [], 15: []}
    for i, rate in enumerate([5, 15, 15, 5, 5, 15], start=3):
        data = report(f"al/run-02/{i:02}-cpu{rate}.json", f"cpu{rate}")
        rates[rate].append(cpu(data, rate))
    diff = median(rates[15]) - median(rates[5])
    assert diff >= 3
    print(f"SESS-01 2/2, GOV-01 6/6 difference {diff:.3f} pp, GOV-03 confirmed FAIL 5/5")
