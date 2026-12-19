"""Independent offline checks of the frozen combined-01 recording. No probe imports."""
import base64
from hashlib import sha256
import json
from pathlib import Path
import re
from uuid import UUID

if not __debug__:
    raise RuntimeError("Run without -O")

ROOT = Path(__file__).resolve().parents[4]
EV = ROOT / "docs/evidence"
RUN = EV / "IT-0008C/combined/combined-01"
M = 1024**2
B, L, MAX = 8*M, 384*M, 416*M


def read(path):
    return json.loads(path.read_bytes())


def digest(path):
    return sha256(path.read_bytes()).hexdigest()


def provenance():
    for line in (RUN/"data.sha256").read_text().splitlines():
        expected, name = line.split()
        assert digest(RUN/name) == expected, name
    meta = read(RUN/"manifest.json")
    for path, expected in meta["inputs"].items():
        assert digest(ROOT/path) == expected, path
    print(len(meta["inputs"]), "inputs")
    return meta["dll"]


def policy(j):
    assert j["cpuRate"] == 500 and j["hardCap"] and j["killOnClose"]
    assert j["commitBytes"] == L and j["maxProcesses"] == 2


def accounting(d, checks, steps):
    parents = [d["parentBefore"], d["parentAfter"]]
    seq = parents + checks[:7] + steps + checks[7:]
    peak = d["beforeResume"]["peakJobMemoryUsed"]
    for row in seq:
        v = row["usage"]
        assert v["available"] and v["returned"] == 16 and v["error"] == 0
        assert v["limitFlags"] & 512 and v["rawLimit"] == L
        current = v["currentBytes"]
        if "privateBytes" in row:
            assert current == row["privateBytes"]
        else:
            assert current == row["rootPrivateUsage"] + row["childPrivateUsage"]
            assert row["rootPrivateUsage"] > 0 and row["childPrivateUsage"] >= row.get("committed", 0)
        assert 0 < current <= L and max(current, peak) <= v["peakBytes"]
        if "peakJobMemoryUsed" in row:
            assert peak <= row["peakJobMemoryUsed"] <= v["peakBytes"]
        peak = v["peakBytes"]
    assert peak <= d["afterWork"]["peakJobMemoryUsed"] == d["afterUsage"]["peakBytes"]
    assert abs(parents[1]["privateBytes"]-parents[0]["privateBytes"]) <= 2*M
    return [p["usage"]["currentBytes"] for p in steps]


def allocation(d, raw, checks):
    points = d["points"]
    u = accounting(d, checks, points)
    pos, time = checks[6]["offset"], checks[6]["timeUs"]
    n = 0
    denied = False
    for i, p in enumerate(points):
        assert time <= p["sendUs"] <= p["responseUs"] <= p["endUs"]
        assert pos <= p["offset"] < p["replyEnd"] and p["sequence"] == i
        pos, time = p["replyEnd"], p["endUs"]
        if i == 0:
            row = ["reserve", 0, 0, 0, MAX, 0, "-", "-"]
        elif i == len(points)-1:
            row = ["release", n, 0, 0, 0, MAX, "-", "-"]
        else:
            assert not denied and i <= d["maximum"]
            denied = p["error"] != 0
            assert denied == (u[i-1]+B > L)
            n += int(not denied)
            row = ["commit", i, 1455 if denied else 0, n*B, MAX-n*B, 0, "R", "R" if denied else "C"]
        assert row == [p[k] for k in "phase attempt error committed reserved free before after".split()]
        marker = ("EV:" + ":".join(map(str,row)) + f":WAIT#{i}#").encode()
        assert marker in raw[p["offset"]:pos]
    assert raw.count(b"EV:") == len(points) and time <= checks[7]["timeUs"]
    assert denied != d["control"] and (n == 24 if not denied else n < 48)
    assert 7*M <= u[n]-u[n-1] <= 9*M and abs(u[-2]-u[n]) < M
    assert abs(u[-2]-u[-1]-n*B) <= 2*M
    recovery = raw[pos:checks[7]["offset"]]
    assert re.search(rb"EV-RECOVERED-z.*?AL-COUNT:\d+:", recovery, re.S)
    last = points[-2]
    assert last["endUs"]-last["responseUs"] >= 250000
    hits = [e for e in d["packets"] if e["code"] == 10]
    assert len(hits) == int(denied)
    for e in hits:
        assert e["processId"] == d["child"]["pid"] and e["sequence"] == last["sequence"]
        assert e["stage"] in ("response","grace") and last["responseUs"] <= e["receiptUs"] <= last["endUs"]
    return n, u[n], u[-2]-u[n], d["afterWork"]["peakJobMemoryUsed"]-L


def cpu_metrics(cpu, checks, raw):
    samples = cpu["samples"]
    assert len(samples) == 11 and cpu["workers"] == 4
    first, last = samples[0], samples[-1]
    wall = last["elapsed100ns"] - first["elapsed100ns"]
    assert first["elapsed100ns"] >= 20_000_000 and wall >= 100_000_000
    assert last["elapsed100ns"] <= (checks[1]["timeUs"]-checks[0]["timeUs"])*10
    pos = checks[0]["offset"]
    for s in samples:
        assert s["active"] == 2 and s["counter"] > 0
        pos = raw.index(f"AL-COUNT:{s['counter']}:".encode(),pos,checks[1]["offset"])+1
    short = []
    for a,b in zip(samples,samples[1:]):
        assert all(a[k] <= b[k] for k in ("user100ns","kernel100ns"))
        assert a["counter"] < b["counter"] and a["elapsed100ns"] < b["elapsed100ns"]
        short.append(sum(b[k]-a[k] for k in ("user100ns","kernel100ns"))*100/(b["elapsed100ns"]-a["elapsed100ns"])/16)
    mean = sum(last[k]-first[k] for k in ("user100ns","kernel100ns"))*100/wall/16
    assert 0 < mean <= 7
    return round(wall/1e7,4),round(mean,4),round(max(short),4)


def continuity(d, checks, raw):
    s = d["session"]
    names = "start measured send-a ack-a send-b ack-b detached released send-c ack-c finished".split()
    assert [c["stage"] for c in checks] == names
    for c in checks:
        assert c["rootMember"] and c["childMember"] and c["active"] == 2
        assert c["root"] == d["root"] and c["child"] == d["child"]
        assert c["offset"] <= len(raw)
        if c["counter"]:
            assert f"AL-COUNT:{c['counter']}:".encode() in raw[:c["offset"]]
    for k in ("timeUs","offset","counter"):
        values = [c[k] for c in checks]
        assert values == sorted(values)
    ids = {k+"Pid": d[k]["pid"] for k in ("owner","root","child")}
    assert len(set(ids.values())) == 3
    guid = s["visits"][0]["receipt"]["observed"]["sessionId"]
    assert UUID(guid).int and re.findall(rb"AL-ACK-(.)",raw) == [b"a",b"b",b"c"]
    progress = checks[1]["counter"]
    for key,i,v in zip("abc",(2,4,8),s["visits"],strict=True):
        r = v["receipt"]
        obs = r["observed"]
        assert r["key"] == key and r["clientPid"] not in ids.values()
        assert obs["sessionId"] == guid and obs["generation"] == 1
        assert all(obs[k] == value for k,value in ids.items())
        assert (v["exitCode"] != 0) == v["forcedExit"] == (key == "b")
        assert progress <= obs["counter"] <= checks[i]["counter"]
        assert f"AL-ACK-{key}".encode() in raw[checks[i]["offset"]:checks[i+1]["offset"]]
        progress = v["counterWhileDetached"]
        assert checks[i+1]["counter"] <= v["counterAfterExit"] < progress
        assert f"AL-COUNT:{progress}:".encode() in raw[checks[i+1]["offset"]:]
        if key == "b":
            assert v["counterAfterExit"] <= checks[6]["counter"] < checks[7]["counter"] <= progress
    assert progress <= checks[-1]["counter"]
    return guid


def replay():
    dll = provenance()
    keys, sessions, owners = set(),set(),set()
    for i, mode in enumerate(["startup-stop","control","limit","limit","limit"]):
        f = RUN/f"{i:02}-{mode}.json"
        d = read(f)
        assert d["mode"] == mode and d["probeSha256"].lower() == dll
        assert int(f.with_suffix(".exit").read_text()) == int(i==0)
        assert d["owner"] == d["ownerAtStop"] and d["rootMemberBeforeResume"]
        owners.add((d["owner"]["pid"],d["owner"]["createdFileTime"]))
        assert d["activeBeforeResume"] == 1 and d["availablePhysicalBytes"] >= 2048*M
        assert d["logicalProcessors"] == 16 and d["pageBytes"] == 4096
        policy(d["beforeResume"])
        assert d["rootExitCode"] == 79 and d["activeAfter"] == 0
        keys.add(d["completionKey"])
        assert all(e["completionKey"] == d["completionKey"] for e in d["packets"])
        new = {e["processId"] for e in d["packets"] if e["code"] == 6}
        for v in [d["beforeUsage"]] + ([d["afterUsage"]] if i else []):
            assert v["rawLimit"] == L and v["limitFlags"] & 512 and v["available"]
            assert v["returned"] == 16 and v["error"] == 0 and 0 < v["currentBytes"] <= L
        if not i:
            assert new == {d["root"]["pid"]} and not d["completed"]
            assert not d["recovered"] and not d["stream"] and not d["points"]
            assert d["failure"] == "Injected failure before resume"
            for k in "child session previousSuspendCount parentBefore parentAfter initialTree sameProcesses afterWork afterUsage childExitCode".split():
                assert d[k] is None
            continue
        assert d["completed"] and d["recovered"] and d["sameProcesses"] and d["initialTree"]
        assert d["previousSuspendCount"] == 1 and d["childExitCode"] == 79
        assert d["control"] == (i==1) and new == {d["root"]["pid"],d["child"]["pid"]}
        policy(d["afterWork"])
        raw = base64.b64decode(d["stream"], validate=True)
        assert f"AL-CHILD:{d['child']['pid']}:{d['child']['createdFileTime']}:READY".encode() in raw
        checks = d["session"]["checks"]
        sessions.add(continuity(d,checks,raw))
        print(f.stem,cpu_metrics(d["session"]["cpu"],checks,raw),allocation(d,raw,checks),
              checks[6]["counter"], checks[7]["counter"], checks[-1]["counter"])
    assert len(keys)==len(owners)==5 and len(sessions)==4


def earlier():
    for i in (1,2):
        data = read(EV/f"IT-0004/al/containment-0{i}.json")
        neg,pos = data["negative"],data["positive"]
        assert neg["commandSha256"]==pos["commandSha256"] and pos["markerCreated"]
        assert neg["assignmentError"] == 5 and not neg["assignmentSucceeded"]
        assert not neg["resumed"] and not neg["markerCreated"] and neg["childPid"] is None
        assert neg["rootExitCode"] == 80 and neg["activeAfter"] == 0
    path = EV/"IT-0008B/pid/history.json"
    hist = read(path)["entries"]
    reused = set()
    for series in ("pair-03","packed-01"):
        for f in sorted((EV/"IT-0008B/ipc"/series).glob("*/*-*.json")):
            d = read(f)
            p = d["Owner"]["Start"]["Process"]
            if not p["Reused"]:
                continue
            assert digest(path) in read(f.parent/"inputs.json")["inputs"].values()
            assert p["RejectedPrior"] and p["AcceptedCurrent"]
            stamp = int(p["CreatedFileTime"])
            old = max(int(h["createdFileTime"]) for h in hist if h["pid"]==p["Pid"] and int(h["createdFileTime"])<stamp)
            assert int(p["PriorCreated"]) == old and d["OwnerExit"]==0
            reused.add(p["Pid"])
            entry = next(h for h in hist if h["pid"]==p["Pid"] and int(h["createdFileTime"])==old)
            source = read(ROOT/entry["source"])
            if "beforeCrash" in source:
                assert source["beforeCrash"]["child"] == dict(pid=p["Pid"],createdFileTime=str(old))
                assert source["childExitCode"] == entry["exitCode"]
            else:
                key = "root" if entry["role"]=="denied" else "child"
                if "negative" in source:
                    source = source["negative" if key=="root" else "positive"]
                assert source[key+"Pid"] == p["Pid"] and int(source[key+"CreatedFileTime"]) == old
                assert source[key+"ExitCode"] == entry["exitCode"] and source["activeAfter"]==0
            assert d["Client"]["Trace"][-1]["Response"]["Stop"] == dict(Exit=79,ActiveAfter=0,SameIdentity=True)
            print(f.relative_to(EV),p["Pid"],old,stamp)
    assert len(reused) == 6


if __name__ == "__main__":
    replay()
    earlier()
