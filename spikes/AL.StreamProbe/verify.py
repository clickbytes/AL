"""Validate each measured case from raw records. No benchmark process required."""
import hashlib
import json
import math
from pathlib import Path
import sys
import run


def need(ok, what):
    if not ok:
        raise ValueError(what)


def digest(id_, frames):
    tile = bytes([id_+1])*16384*64
    h = hashlib.sha256()
    for _ in range(frames // 64):
        h.update(tile)
    h.update(tile[:(frames%64)*16384])
    return h.hexdigest().upper()


def percentile(times, q):
    return sorted(times)[math.ceil(len(times)*q)-1]


def point(d, mode, n, rate, seconds):
    need(d["Mode"] == mode and d["Config"] == dict(Sessions=n, Rate=rate, Seconds=seconds), "config")
    need(d["Exit"] == (0 if mode=="pipe" else None), "producer cleanup")
    need((d["OwnerCpuMs"] is None)==(mode=="local"), "owner CPU")
    s = d["Sample"]
    frames = seconds*rate*64//n
    need(len(s["Senders"]) == len(s["Receivers"]) == n, "channel count")
    for i, (src, dest) in enumerate(zip(s["Senders"],s["Receivers"], strict=True)):
        need(src["Accepted"]==src["Written"]==dest["Count"]==frames, "frames")
        need(0 <= src["MaxQueued"] <= 4 and 0 <= src["Waits"] <= frames, "queue")
        need(0 <= src["MaxWaitMs"] <= s["DataMs"], "wait")
        need(dest["Digest"]==digest(i, frames), "payload")
        need(0 < dest["MaxGapMs"] <= dest["LastMs"] <= s["DataMs"], "timing")
        need((dest["Stall"] is not None)==(i==0), "unexpected pause")
    pause = s["Receivers"][0]["Stall"]
    start, end = pause["StartMs"], pause["EndMs"]
    need(0 < start < end <= s["DataMs"] and end-start >= 1999, "stall duration")
    need(0 <= pause["Before"] <= pause["After"] <= frames*(n-1), "peer progress")
    trace = s["Trace"]
    need(len(trace)==4*seconds, "trace")
    for i, row in enumerate(trace):
        need(row["Id"] == i+2 and 0 <= row["Latency"] < 2000, "control")
        need(0 <= row["First"] <= frames and row["First"] <= row["Total"] <= frames*n, "counters")
        need(0 <= row["Read"] <= frames*n and 0 <= row["At"] <= s["DataMs"], "position")
        if i:
            need(all(row[k]>=trace[i-1][k] for k in ("First","Total","Read","At")), "regression")
    times = [r["Latency"] for r in trace]
    paused = [r["Latency"] for r in trace if start<=r["At"]<=end]
    need(paused and 0 <= s["StartMs"]<2000 and 0 <= s["StopMs"]<5000, "control milestones")
    throughput = 1000*seconds*rate/s["DataMs"]
    progress = pause["After"]-pause["Before"]
    return dict(mode=mode, n=n, rate=rate, mib=seconds*rate, speed=throughput, peerFrames=progress,
                gap=max(x["MaxGapMs"] for x in s["Receivers"]),
                queue=max(x["MaxQueued"] for x in s["Senders"]),
                waits=sum(x["Waits"] for x in s["Senders"]),
                maxWait=max(x["MaxWaitMs"] for x in s["Senders"]),
                p50=percentile(times,.5), p95=percentile(times,.95), maximum=max(times),
                paused=len(paused), pausedP95=percentile(paused,.95), stop=s["StopMs"],
                finish=d["FinishMs"], setup=d["SetupMs"], cpu=d["ClientCpuMs"]+(d["OwnerCpuMs"] or 0),
                passed=throughput>=rate*.98 and (n==1 or progress>0), fast=percentile(times,.95)<=50)


def verify(folder):
    meta = json.loads((folder/"inputs.json").read_bytes())
    for path, digest_ in meta["inputs"].items():
        need(run.sha(run.ROOT / path)==digest_, "changed " + path)
    result = []
    for i, args in enumerate(run.cases(meta["short"]), 1):
        p = folder/f"{i:02}-{args[0]}-{args[1]}-{args[2]}.json"
        result.append(point(json.loads(p.read_bytes()), *args))
    return result


if __name__=="__main__":
    print(json.dumps(verify(Path(sys.argv[1])), indent=2))
