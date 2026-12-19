"""Ten minutes of spaced CLI visits per deployment. Offline replay by default."""
import json
from pathlib import Path
from statistics import median
import subprocess
import sys
import time
import uuid

from broker_series import Counters, check_call, decode, invoke, record, require, sample, sha, stamp, until


def capture(exe, mode, stream):
    instance = str(uuid.uuid4())
    origin = time.perf_counter_ns()
    record(stream, mode=mode, start=stamp(), instance=instance, exe=sha(exe),
           libraries={p.name:sha(p) for p in exe.parent.glob("*.dll")})
    with subprocess.Popen([exe,"serve",instance,"--idle-ms","25000"], stdin=subprocess.DEVNULL,
            stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL,
            creationflags=subprocess.CREATE_NO_WINDOW) as server:
        try:
            time.sleep(1)
            counters = Counters()
            initial = sample(server, counters, origin)
            first = invoke(exe, instance, None, 0)
            generation = first["reply"]["generation"]
            seen = set()
            check_call(first, instance, generation, server.pid, 0, seen)
            epoch = time.monotonic()
            record(stream, pid=server.pid, initial=initial, first=first)
            for i in range(61):
                target = epoch + i*10
                until(target)
                offset = (time.monotonic()-epoch)*1000
                calls = []
                for n in (0,80+i):
                    call = invoke(exe, instance, generation, n)
                    check_call(call, instance, generation, server.pid, n, seen)
                    calls.append(call)
                until(target+1)
                point = sample(server, counters, origin)
                require(point["born"] == initial["born"], "Owner changed")
                record(stream, visit=i, offsetMs=offset, calls=calls, sample=point)
            code = server.wait(timeout=35)
            record(stream, code=code, exit=stamp())
            require(code == 0, "Owner failed")
        finally:
            if server.poll() is None:
                try:
                    server.wait(timeout=35)
                except subprocess.TimeoutExpired:
                    server.kill()
                    server.wait(timeout=5)


def replay(path, manifest):
    events = iter(map(decode,path.read_bytes().splitlines()))
    require(next(events) == dict(script=sha(Path(__file__)), helpers=sha(Path(__file__).with_name("broker_series.py"))),
            "Runner changed")
    result, seen, owners = {}, set(), set()
    for mode in ("managed","aot"):
        head, ready = next(events), next(events)
        files = manifest["managed"] if mode == "managed" else {"AL.Runtime.exe":manifest["aot"]}
        require(head["mode"] == mode and head["exe"] == files["AL.Runtime.exe"] and
                head["libraries"] == {p:v for p,v in files.items() if p.endswith(".dll")}, "Build changed")
        generation = ready["first"]["reply"]["generation"]
        require(uuid.UUID(generation).int and generation not in owners and
                uuid.UUID(head["instance"]).int and ready["pid"] > 0, "Owner identity")
        owners.add(generation)

        def verify(call, n):
            check_call(call, head["instance"], generation, ready["pid"], n, seen)

        verify(ready["first"], 0)
        points, lag = [], []
        previous = ready["initial"]
        end = ready["first"]["end"]
        for i in range(61):
            row = next(events)
            require(row["visit"] == i, "Visit order")
            lag.append(row["offsetMs"] - i*10000)
            for n, call in zip((0,80+i),row["calls"],strict=True):
                verify(call,n)
                require(call["start"] >= end, "Overlapping visits")
                end = call["end"]
            point = row["sample"]
            require(point["born"] == previous["born"] and point["ns"] > previous["ns"] and
                    all(point[k] > 0 for k in ("commit","handles","private","rss")), "Sample")
            points.append(point)
            previous = point
        require(next(events)["code"] == 0, "Owner exit")
        require(min(lag) > -1 and lag[-1] >= -1 and
                points[-1]["ns"] - ready["initial"]["ns"] >= 600*10**9, "Visit duration")
        def window(a,b):
            return {k:median(p[k] for p in points[a:b]) for k in ("handles","private","commit","rss")}
        early, late = window(6,18), window(49,61)
        delta = {k:late[k]-v for k,v in early.items()}
        result[mode] = dict(early=early, late=late, delta=delta, maxLagMs=max(lag),
            investigate=delta["handles"] > 16 or delta["commit"] > 8*2**20)
    require(len(seen) == 246 and next(events,None) is None, "Accounting")
    return result


if __name__ == "__main__":
    if len(sys.argv) not in (3,5):
        raise SystemExit("broker_continuity.py [MANAGED AOT] MANIFEST OUTPUT_JSONL")
    manifest = decode(Path(sys.argv[-2]).read_bytes())
    path = Path(sys.argv[-1])
    if len(sys.argv) == 5:
        with path.open("x", encoding="utf-8") as stream:
            record(stream, script=sha(Path(__file__)), helpers=sha(Path(__file__).with_name("broker_series.py")))
            for mode, name in zip(("managed","aot"),sys.argv[1:3],strict=True):
                capture(Path(name).resolve(strict=True), mode, stream)
    print(json.dumps(replay(path,manifest),indent=2))
