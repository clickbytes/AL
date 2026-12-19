"""Paired, well-formed CLI requests against an isolated owner. Offline replay by default."""
from concurrent.futures import ThreadPoolExecutor
import ctypes
from ctypes import wintypes
from datetime import datetime, timezone
import hashlib
import json
import math
from pathlib import Path
import statistics
import subprocess
import sys
import time
import uuid

from broker_idle import Counters
from broker_race import STATUS, decode, require


def stamp():
    return datetime.now(timezone.utc).isoformat()


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def until(target):
    remaining = target - time.monotonic()
    if remaining > 0:
        time.sleep(remaining)


def invoke(exe, instance, generation, columns):
    args = [exe, "broker", instance, "status" if columns == 0 else "measure"]
    if generation:
        args += ["--generation", generation]
    body = json.dumps(dict(columns=columns, rows=24)).encode() if columns else b""
    start = time.perf_counter_ns()
    proc = subprocess.run(args, input=body, timeout=9, capture_output=True)
    end = time.perf_counter_ns()
    require(proc.returncode == 0 and not proc.stderr, f"Client failed: {proc.returncode}")
    return dict(columns=columns, start=start, end=end, reply=decode(proc.stdout))


def check_call(call, instance, generation, pid, columns, seen):
    reply = call["reply"]
    require(set(reply) == {"ownerPid","instance","generation","requestId","result"}, "Envelope")
    require((reply["instance"], reply["generation"], reply["ownerPid"]) == (instance, generation, pid),
            "Owner changed")
    require(call["columns"] == columns and call["start"] < call["end"], "Wrong call")
    key = uuid.UUID(reply["requestId"])
    require(key.int and key not in seen, "Duplicate ID")
    seen.add(key)
    expected = STATUS if columns == 0 else dict(cells=columns*24, displayed=columns*24)
    require(json.dumps(reply["result"], sort_keys=True) == json.dumps(expected, sort_keys=True), "Wrong result")


def sample(server, counters, origin):
    api = counters.api
    api.GetProcessHandleCount.argtypes = [wintypes.HANDLE, ctypes.POINTER(wintypes.DWORD)]
    handle = api.OpenProcess(0x0400 | 0x0010, False, server.pid)
    if not handle:
        raise ctypes.WinError(ctypes.get_last_error())
    try:
        require(server.poll() is None, "Lost process")
        data = counters.read(handle, origin)
        values = [ctypes.c_uint64() for _ in range(4)]
        handles = wintypes.DWORD()
        if not api.GetProcessTimes(handle, *map(ctypes.byref, values)) or not api.GetProcessHandleCount(
                handle, ctypes.byref(handles)):
            raise ctypes.WinError(ctypes.get_last_error())
        return dict(born=values[0].value, handles=handles.value, **data)
    finally:
        api.CloseHandle(handle)

def record(stream, **fields):
    print(json.dumps(fields, separators=(",",":")), file=stream, flush=True)


def series(exe, mode, run, stream, pool, seen):
    instance = str(uuid.uuid4())
    origin = time.perf_counter_ns()
    record(stream, event="start", instance=instance, mode=mode, series=run, utc=stamp(),
           exe=sha(exe), libraries={p.name:sha(p) for p in exe.parent.glob("*.dll")})
    server = subprocess.Popen([exe,"serve",instance,"--idle-ms","6000"], stdin=subprocess.DEVNULL,
                              stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL,
                              creationflags=subprocess.CREATE_NO_WINDOW)
    try:
        until(time.monotonic()+1)
        counters = Counters()
        initial = sample(server, counters, origin)
        first = invoke(exe, instance, None, 0)
        generation = first["reply"]["generation"]
        check_call(first, instance, generation, server.pid, 0, seen)
        record(stream, event="ready", pid=server.pid, sample=initial, call=first)
        epoch = time.monotonic()
        for window in range(5):
            for pair in range(5):
                until(epoch + window*10 + pair*2)
                columns = 80 + window*5 + pair
                futures = [pool.submit(invoke, exe, instance, generation, n) for n in (0,columns)]
                calls = [f.result() for f in futures]
                for call, col in zip(calls,(0,columns)):
                    check_call(call, instance, generation, server.pid, col, seen)
                record(stream, event="pair", window=window, pair=pair, calls=calls)
            until(epoch + window*10 + 9)
            control = invoke(exe, instance, generation, 120+window)
            check_call(control, instance, generation, server.pid, 120+window, seen)
            point = sample(server, counters, origin)
            require(point["born"] == initial["born"], "New identity")
            record(stream, event="control", window=window, call=control, sample=point)
        until(epoch+50)
    finally:
        code = server.wait(timeout=15)
        record(stream, event="exit", code=code, utc=stamp())
    require(code == 0, "Owner failed")
    print(mode, run, "PASS", flush=True)


def capture(folder, binaries):
    folder.mkdir(parents=True)
    with (folder/"series.jsonl").open("x", encoding="utf8") as stream, ThreadPoolExecutor(2) as pool:
        seen = set()
        record(stream, schema=1, script=sha(Path(__file__)))
        for run in range(3):
            order = ("managed", "aot") if run != 1 else ("aot", "managed")
            for mode in order:
                series(binaries[mode], mode, run, stream, pool, seen)

def replay(folder):
    events = iter(map(decode, (folder/"series.jsonl").read_bytes().splitlines()))
    def take(name):
        row = next(events)
        require(row["event"] == name, "Order")
        return row

    meta = next(events)
    require(meta == dict(schema=1, script=sha(Path(__file__))), "Changed runner")
    seen, owners, instances = set(), set(), set()
    times, stats, fingerprints = {}, {}, {}
    for run in range(3):
        for mode in (("managed","aot") if run != 1 else ("aot","managed")):
            head = take("start")
            key = head["instance"]
            require(head["mode"] == mode and head["series"] == run and uuid.UUID(key).int
                    and key not in instances, "Series")
            instances.add(key)
            fingerprint = head["exe"], head["libraries"]
            require(fingerprints.setdefault(mode, fingerprint) == fingerprint, "Build changed")
            ready = take("ready")
            pid, generation = ready["pid"], ready["call"]["reply"]["generation"]
            require(pid > 0 and uuid.UUID(generation).int and generation not in owners, "Owner")
            owners.add(generation)
            check_call(ready["call"],key,generation,pid,0,seen)
            points = [ready["sample"]]
            elapsed = times.setdefault(mode, [])
            def valid(call, col):
                check_call(call,key,generation,pid,col,seen)
                elapsed.append((call["end"]-call["start"])/1e6)
            for w in range(5):
                for i in range(5):
                    row = take("pair")
                    require((row["window"],row["pair"]) == (w,i), "Pair")
                    a,b = row["calls"]
                    valid(a,0)
                    valid(b,80+w*5+i)
                row = take("control")
                require(row["window"] == w, "Control")
                valid(row["call"],120+w)
                points.append(row["sample"])
            require(take("exit")["code"] == 0, "Owner exit")
            require(all(p["born"] == points[0]["born"] and p["handles"] > 0 and p["commit"] > 0
                        for p in points), "Sample")
            require(all(b["ns"] > a["ns"] for a,b in zip(points,points[1:])), "Sample order")
            stats.setdefault(mode,[]).append(dict(handles=[p["handles"] for p in points],
                                                 commit=[p["commit"] for p in points]))
    require(len(seen) == 336 and next(events,None) is None, "Accounting")
    return {m:dict(n=len(v),medianMs=statistics.median(v),p95Ms=sorted(v)[math.ceil(.95*len(v))-1],
                   maxMs=max(v),series=stats[m]) for m,v in times.items()}


if __name__ == "__main__":
    if len(sys.argv) not in (2,4):
        raise SystemExit("broker_series.py [MANAGED_EXE AOT_EXE] DIRECTORY")
    folder = Path(sys.argv[-1])
    if len(sys.argv) == 4:
        capture(folder,dict(zip(("managed","aot"),(Path(p).resolve(strict=True) for p in sys.argv[1:3]))))
    print(json.dumps(replay(folder), indent=2))
