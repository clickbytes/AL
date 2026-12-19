"""Observe a pinned read-only call near natural owner exit on a private GUID."""
from concurrent.futures import ThreadPoolExecutor
import json
from pathlib import Path
import subprocess
import sys
import time
import uuid

from broker_race import STATUS, decode, require, guid
from broker_series import sha, until


OFFSETS = ((1100,1440,1500,1575,1800), (1800,1575,1500,1440,1100), (1500,1100,1800,1440,1575))


def waited(server):
    code = server.wait(timeout=12)
    return code, time.monotonic_ns()


def read(exe, key, generation=None):
    cmd = [exe, "broker", key, "status"]
    if generation:
        cmd.extend(["--generation", generation])
    result = subprocess.run(cmd, capture_output=True, timeout=9, stdin=subprocess.DEVNULL)
    if result.returncode == 0:
        require(not result.stderr, "Unexpected stderr")
        return decode(result.stdout)
    require(result.returncode == 2 and not result.stdout, "Unexpected CLI refusal")
    return decode(result.stderr)


def probe(exe, delay, pool):
    key = str(uuid.uuid4())
    with subprocess.Popen([exe,"serve",key,"--idle-ms","1600"], stdin=subprocess.DEVNULL,
            stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
            creationflags=subprocess.CREATE_NO_WINDOW) as server:
        done = pool.submit(waited, server)
        try:
            time.sleep(.65)
            require(server.poll() is None, "Owner exited before first status")
            first = read(exe, key)
            origin = time.monotonic_ns()
            require(first["ownerPid"] == server.pid and first["instance"] == key and
                    first["result"] == STATUS, "Wrong initial reply")
            generation = guid(first["generation"])
            until(origin/1e9 + delay/1000)
            before = server.poll()
            start = time.monotonic_ns()
            second = read(exe, key, generation)
            end = time.monotonic_ns()
            after = server.poll()
            code, exited = done.result(timeout=12)
            final = read(exe, key, generation)
            return dict(delay=delay, pid=server.pid, instance=key, first=first, second=second,
                        startMs=(start-origin)/1e6, endMs=(end-origin)/1e6,
                        before=before, after=after, exit=code, exitMs=(exited-origin)/1e6, final=final)
        finally:
            if server.poll() is None:
                try:
                    server.wait(timeout=6)
                except subprocess.TimeoutExpired:
                    server.kill()
                    server.wait(timeout=5)


def schedule():
    for series, offsets in enumerate(OFFSETS):
        for mode in (("aot","managed") if series == 1 else ("managed","aot")):
            for delay in offsets:
                yield mode, series, delay


def verify(row, mode, series, delay, seen):
    require((row["mode"],row["series"],row["delay"]) == (mode,series,delay), "Order")
    require(row["exit"] == 0 and row["pid"] > 0 and row["exitMs"] > 0 and
            delay - 1 <= row["startMs"] < row["endMs"], "Timing or exit")
    require((row["before"],row["after"]) in ((None,None),(None,0),(0,0)), "Owner state")
    require(row["final"] == {"error":"owner_unavailable"}, "Stale generation attached")
    first = row["first"]

    def remember(value):
        key = guid(value)
        require(key not in seen, "Repeated identity")
        seen.add(key)
    remember(row["instance"])
    remember(first["generation"])

    def valid(reply):
        remember(reply["requestId"])
        require(reply == dict(ownerPid=row["pid"], instance=row["instance"], generation=first["generation"],
                             result=STATUS, requestId=reply["requestId"]), "Incorrect reply")
    valid(first)
    reply = row["second"]
    if "error" in reply:
        require(set(reply) == {"error"} and reply["error"] in
                ("owner_busy", "owner_unavailable", "unknown_peer", "connection_lost", "timeout"),
                "Unexpected refusal")
        return reply["error"]
    valid(reply)
    require(row["before"] is None, "Reply after exit")
    return "ok"


def capture(path, binaries):
    with path.open("x", encoding="utf-8") as out, ThreadPoolExecutor(1) as pool:
        prints = {m:dict(exe=sha(p), libraries={f.name:sha(f) for f in p.parent.glob("*.dll")})
                  for m,p in binaries.items()}
        print(json.dumps(dict(builds=prints, script=sha(Path(__file__)))),file=out,flush=True)
        seen = set()
        for mode, series, delay in schedule():
            row = dict(mode=mode, series=series, **probe(binaries[mode],delay,pool))
            print(json.dumps(row), file=out, flush=True)
            verify(row,mode,series,delay,seen)


def replay(path):
    events = iter(map(decode,path.read_bytes().splitlines()))
    header = next(events)
    require(header["script"] == sha(Path(__file__)) and set(header["builds"]) == {"managed","aot"},
            "Unrecognized run")
    counts, review, seen = {}, [], set()
    for mode, series, delay in schedule():
        row = next(events)
        result = verify(row,mode,series,delay,seen)
        mode_counts = counts.setdefault(mode, {})
        mode_counts[result] = mode_counts.get(result,0) + 1
        if result not in ("ok","owner_busy","owner_unavailable") or (delay == 1100 and result != "ok"):
            review.append([mode, series, delay, result])
    require(next(events,None) is None,"Extra observations")
    return dict(counts=counts, review=review, owners=30, postExitRefusals=30)


if __name__ == "__main__":
    if len(sys.argv) not in (2,4):
        raise SystemExit("broker_idle_edge.py [MANAGED AOT] OUTPUT_JSONL")
    path = Path(sys.argv[-1])
    if len(sys.argv) == 4:
        capture(path, dict(zip(("managed","aot"), map(Path,sys.argv[1:3]))))
    print(json.dumps(replay(path)))
