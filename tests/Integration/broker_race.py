"""Windows broker race and offline replay. See docs/evidence/IT-0010/race/plan.md."""

from concurrent.futures import ThreadPoolExecutor
import ctypes
from ctypes import wintypes as win
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import threading
from time import perf_counter_ns
from uuid import UUID, uuid4


LIMIT = 20
LIMIT_NS = LIMIT * 10**9
GRIDS = (None, (1, 1), (80, 24), (32767, 32767), (1, 32767),
         (113, 81), (64, 32), (120, 40))
STATUS = dict(protocol=1, reflection=False, capacity=4, modules=[
    dict(id=name, version="1.0.0", state="running") for name in ("al.grid", "al.display")
])


def require(condition, message):
    if not condition:
        raise ValueError(message)


def unique_fields(pairs):
    result = dict(pairs)
    require(len(result) == len(pairs), "Duplicate JSON key")
    return result


def decode(raw):
    return json.loads(raw, object_pairs_hook=unique_fields)


def guid(value):
    parsed = UUID(value)
    require(str(parsed) == value.lower() and parsed.int, "Expected nonzero D GUID")
    return str(parsed)


def command(grid):
    if grid is None:
        return "status", ""
    return "measure", json.dumps(dict(columns=grid[0], rows=grid[1]))


def invoke(exe, instance, grid, barrier, origin):
    operation, payload = command(grid)
    # File-backed capture avoids an unbounded pipe drain if a descendant inherits stdout.
    with tempfile.TemporaryFile() as out, tempfile.TemporaryFile() as err:
        barrier.wait(timeout=LIMIT)
        start = perf_counter_ns()
        with subprocess.Popen([exe, "broker", instance, operation], stdin=subprocess.PIPE,
                              stdout=out, stderr=err) as child:
            try:
                remaining = LIMIT_NS - (perf_counter_ns() - start)
                child.communicate(payload.encode(), timeout=remaining / 1e9)
            except subprocess.TimeoutExpired:
                child.kill()  # only this CLI child
                raise
            end = perf_counter_ns()
        out.seek(0)
        return dict(operation=operation, stdin=payload, pid=child.pid, exit=child.returncode,
                    startNs=start - origin, endNs=end - origin, stderrBytes=os.fstat(err.fileno()).st_size,
                    stdout=out.read(8192).decode("utf-8"), stdoutBytes=os.fstat(out.fileno()).st_size)


def launch(exe, instance, grids, origin):
    barrier = threading.Barrier(len(grids))
    with ThreadPoolExecutor(len(grids)) as pool:
        jobs = [pool.submit(invoke, exe, instance, grid, barrier, origin) for grid in grids]
        return [job.result() for job in jobs]


def observe_exit(exe, pid, origin):
    kernel = ctypes.WinDLL("kernel32", use_last_error=True)
    kernel.OpenProcess.argtypes = [win.DWORD, win.BOOL, win.DWORD]
    kernel.OpenProcess.restype = win.HANDLE
    kernel.QueryFullProcessImageNameW.argtypes = [win.HANDLE, win.DWORD, win.LPWSTR, win.LPDWORD]
    kernel.WaitForSingleObject.argtypes = [win.HANDLE, win.DWORD]
    kernel.WaitForSingleObject.restype = win.DWORD
    kernel.GetExitCodeProcess.argtypes = [win.HANDLE, win.LPDWORD]
    kernel.CloseHandle.argtypes = [win.HANDLE]
    handle = kernel.OpenProcess(0x100000 | 0x1000, False, pid)  # SYNCHRONIZE | QUERY_LIMITED_INFORMATION
    if not handle:
        raise ctypes.WinError(ctypes.get_last_error())
    try:
        image = ctypes.create_unicode_buffer(32768)
        size = win.DWORD(len(image))
        if not kernel.QueryFullProcessImageNameW(handle, 0, image, ctypes.byref(size)):
            raise ctypes.WinError(ctypes.get_last_error())
        same = exe.samefile(image.value)
        start = perf_counter_ns()
        initial = kernel.WaitForSingleObject(handle, 0)
        final = kernel.WaitForSingleObject(handle, LIMIT * 1000) if same else initial
        end = perf_counter_ns()
        code = win.DWORD()
        if not kernel.GetExitCodeProcess(handle, ctypes.byref(code)):
            raise ctypes.WinError(ctypes.get_last_error())
        return dict(pid=pid, sameImage=same, initialWait=initial, finalWait=final,
                    exit=code.value, startNs=start - origin, endNs=end - origin)
    finally:
        kernel.CloseHandle(handle)


def interval(row, after):
    start, end = row["startNs"], row["endNs"]
    require(type(start) is type(end) is int and after <= start < end <= start + LIMIT_NS,
            "Invalid or out-of-budget timing")


def check_clients(rows, grids, instance, requests, after):
    owners = set()
    clients = set()
    for row, grid in zip(rows, grids, strict=True):
        interval(row, after)
        require((row["operation"], row["stdin"]) == command(grid), "Unexpected command")
        require(type(row["pid"]) is int and row["pid"] > 0, "Invalid client PID")
        clients.add(row["pid"])
        require(type(row["exit"]) is int and row["exit"] == 0 and row["stderrBytes"] == 0,
                "Client failed or wrote stderr")
        require(len(row["stdout"].encode()) == row["stdoutBytes"], "Truncated output")
        reply = decode(row["stdout"])
        require(set(reply) == {"instance", "ownerPid", "generation", "requestId", "result"}
                and guid(reply["instance"]) == instance, "Wrong envelope or instance")
        expected = STATUS
        if grid is not None:
            cells = grid[0] * grid[1]
            expected = dict(cells=cells, displayed=cells)
        require(json.dumps(reply["result"], sort_keys=True) == json.dumps(expected, sort_keys=True),
                "Wrong result")
        request = guid(reply["requestId"])
        require(request not in requests, "Duplicate request")
        requests.add(request)
        pid = reply["ownerPid"]
        require(type(pid) is int and 0 < pid < 2**32, "Invalid owner PID")
        owners.add((pid, guid(reply["generation"])))
    require(max(r["startNs"] for r in rows) < min(r["endNs"] for r in rows),
            "Client calls did not overlap")
    require(len(owners) == 1, "Multiple owners or generations")
    pid, generation = owners.pop()
    require(len(clients) == len(grids) and pid not in clients, "Expected distinct processes")
    return pid, generation, max(row["endNs"] for row in rows)


def check_exit(row, pid, after):
    interval(row, after)
    require(row["pid"] == pid and row["sameImage"] is True and row["initialWait"] == 258
            and row["finalWait"] == 0 and type(row["exit"]) is int and row["exit"] == 0,
            "Expected live owner of the same image, then successful exit")


def exercise(stream, executables=None):
    origin = perf_counter_ns()

    def event(produce, validate=None):
        record = decode(stream.readline()) if executables is None else produce()
        # Persist only contract-checked stdout. An unexpected diagnostic could expose paths.
        result = validate(record) if validate else record
        if executables is not None:
            print(json.dumps(record, separators=(",", ":")), file=stream, flush=True)
        return result

    libraries = {"AL.Runtime.dll", "AL.Contracts.dll", "Abstractions.dll"}

    def publication():
        paths = {**executables, **{name: executables["managed"].with_name(name) for name in sorted(libraries)}}
        return {key: hashlib.sha256(path.read_bytes()).hexdigest() for key, path in paths.items()}

    manifest = event(publication)
    legacy = {"managed", "aot"}
    if set(manifest) == legacy and executables is None:
        print("Legacy archive: managed apphost only, application DLLs not identified")
    else:
        require(set(manifest) == legacy | libraries, "Missing publication files")
    require(manifest["managed"] != manifest["aot"]
            and all(len(bytes.fromhex(value)) == 32 for value in manifest.values()), "Bad publication hashes")
    requests, instances, generations = set(), set(), set()
    after = 0
    for mode in ("managed", "aot"):
        for number in range(1, 4):
            marker = event(lambda: dict(mode=mode, round=number, instance=str(uuid4())))
            instance = guid(marker["instance"])
            require(marker["mode"] == mode and marker["round"] == number and instance not in instances,
                    "Wrong round")
            instances.add(instance)
            for grids in (GRIDS, (None,)):
                pid, generation, last = event(
                    lambda: launch(executables[mode], instance, grids, origin),
                    lambda rows: check_clients(rows, grids, instance, requests, after))
                require(generation not in generations, "Generation reused")
                generations.add(generation)
                owner = event(lambda: observe_exit(executables[mode], pid, origin))
                check_exit(owner, pid, last)
                after = owner["endNs"]
            print(f"PASS {mode} round {number}", flush=True)
    if executables is None:
        require(not stream.read(), "Extra records")


def main(args):
    if len(args) not in (1, 3):
        raise SystemExit("broker_race.py [MANAGED_EXE AOT_EXE] REPORT_DIRECTORY")
    folder = Path(args[-1])
    report = folder / "race.jsonl"
    if len(args) == 3:
        require(os.name == "nt" and ctypes.sizeof(ctypes.c_void_p) == 8, "Requires 64-bit Windows")
        executables = dict(managed=Path(args[0]).resolve(strict=True), aot=Path(args[1]).resolve(strict=True))
        folder.mkdir()
        with report.open("x", encoding="utf-8") as stream:
            exercise(stream, executables)
    with report.open(encoding="utf-8") as stream:
        exercise(stream)
    print("PASS replay: 6 races, 54 client results, 12 owner exits")


if __name__ == "__main__":
    main(sys.argv[1:])
