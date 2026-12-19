"""Measure a Windows broker without clients, or recompute from idle.jsonl."""

import ctypes as c
from ctypes import wintypes as w
from datetime import datetime, timezone
import hashlib
import json
import math
import os
from pathlib import Path
import statistics
import subprocess
import sys
import tempfile
from time import perf_counter_ns, sleep
from uuid import UUID, uuid4

from broker_race import STATUS, decode, guid, require

SECOND = 10**9
MIB = 2**20
IDLE_MS = 80_000
WARMUP = 8
INTERVALS = 60
MODES = ("managed", "aot")


class Memory(c.Structure):
    """PROCESS_MEMORY_COUNTERS_EX2, Windows SDK Psapi.h."""
    _fields_ = [
        ("cb", w.DWORD), ("faults", w.DWORD), ("peak", c.c_size_t),
        ("rss", c.c_size_t), ("quotaAndPagefile", c.c_size_t * 6),
        ("commit", c.c_size_t), ("private", c.c_size_t), ("shared", c.c_uint64)
    ]


class Counters:
    def __init__(self):
        self.api = api = c.WinDLL("kernel32", use_last_error=True)
        api.OpenProcess.argtypes = [w.DWORD, w.BOOL, w.DWORD]
        api.OpenProcess.restype = w.HANDLE
        api.CloseHandle.argtypes = [w.HANDLE]
        api.GetProcessTimes.argtypes = [w.HANDLE] + [c.POINTER(c.c_uint64)] * 4
        api.K32GetProcessMemoryInfo.argtypes = [w.HANDLE, c.POINTER(Memory), w.DWORD]
        api.GetActiveProcessorCount.argtypes = [w.WORD]

    def read(self, handle, start):
        counters = [c.c_uint64() for _ in range(4)]
        memory = Memory(cb=c.sizeof(Memory))
        count = self.api.GetActiveProcessorCount(0xffff)  # all processor groups
        before = perf_counter_ns()
        if not self.api.GetProcessTimes(handle, *map(c.byref, counters)):
            raise c.WinError(c.get_last_error())
        after = perf_counter_ns()
        if not self.api.K32GetProcessMemoryInfo(handle, c.byref(memory), memory.cb):
            raise c.WinError(c.get_last_error())
        return dict(ns=(before + after) // 2 - start, queryNs=after - before, logical=count,
                    kernel100ns=counters[2].value, user100ns=counters[3].value,
                    private=memory.private, commit=memory.commit, rss=memory.rss)

    def samples(self, server, start):
        handle = self.api.OpenProcess(0x0400 | 0x0010, False, server.pid)  # QUERY_INFORMATION, VM_READ
        if not handle:
            raise c.WinError(c.get_last_error())
        try:
            for step in range(INTERVALS + 1):
                pause = WARMUP if not step else 1
                deadline = perf_counter_ns() + pause * SECOND
                while (remaining := deadline - perf_counter_ns()) > 0:
                    sleep(remaining / SECOND)
                require(server.poll() is None, "Server exited before sample")
                yield self.read(handle, start)
        finally:
            self.api.CloseHandle(handle)


def display_drivers():
    import winreg
    drivers = []
    path = r"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"
    with winreg.OpenKey(winreg.HKEY_LOCAL_MACHINE, path) as devices:
        for index in range(winreg.QueryInfoKey(devices)[0]):
            name = winreg.EnumKey(devices, index)
            if name.isdecimal():
                try:
                    with winreg.OpenKey(devices, name) as key:
                        drivers.append(winreg.QueryValueEx(key, "DriverVersion")[0])
                except OSError:
                    continue
    return drivers


def host():
    import winreg
    with winreg.OpenKey(winreg.HKEY_LOCAL_MACHINE, r"HARDWARE\DESCRIPTION\System\CentralProcessor\0") as key:
        cpu = winreg.QueryValueEx(key, "ProcessorNameString")[0].strip()
    scheme = c.c_void_p()
    power = None
    if c.windll.powrprof.PowerGetActiveScheme(None, c.byref(scheme)) == 0:
        try:
            power = str(UUID(bytes_le=c.string_at(scheme, 16)))
        finally:
            c.windll.kernel32.LocalFree(scheme)
    return dict(cpu=cpu, windows=list(sys.getwindowsversion()[:3]), python=sys.version.split()[0],
                powerScheme=power, displayDrivers=display_drivers(),
                primaryScreen=[c.windll.user32.GetSystemMetrics(i) for i in (0, 1)])


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def status(exe, instance, start):
    with tempfile.TemporaryFile() as output, tempfile.TemporaryFile() as errors:
        before = perf_counter_ns()
        client = subprocess.Popen([exe, "broker", instance, "status"], creationflags=subprocess.CREATE_NO_WINDOW,
                                  stdin=subprocess.DEVNULL, stdout=output, stderr=errors)
        code = client.wait(timeout=20)
        end = perf_counter_ns()
        output.seek(0)
        require(code == 0 and not os.fstat(errors.fileno()).st_size, "Status failed")
        require(os.fstat(output.fileno()).st_size <= 8192, "Excessive status response")
        return dict(startNs=before-start, endNs=end-start, exit=code, stdout=output.read().decode())


def check_status(header, result):
    require(result["exit"] == 0 and 0 < result["endNs"] - result["startNs"] <= 20 * SECOND,
            "Invalid status timing or exit")
    reply = decode(result["stdout"])
    require(set(reply) == {"instance", "ownerPid", "generation", "requestId", "result"}
            and guid(reply["instance"]) == header["instance"] and reply["ownerPid"] == header["pid"]
            and json.dumps(reply["result"], sort_keys=True) == json.dumps(STATUS, sort_keys=True),
            "Unexpected broker identity or status")
    guid(reply["generation"])
    guid(reply["requestId"])


def record(stream, row):
    print(json.dumps(row, separators=(",", ":")), file=stream, flush=True)


def measure(stream, mode, exe):
    metadata = dict(mode=mode, exe=digest(exe), instance=str(uuid4()), idleMs=IDLE_MS,
                    utc=datetime.now(timezone.utc).isoformat())
    if mode == "managed":
        metadata["dll"] = digest(exe.with_suffix(".dll"))
    counters = Counters()
    start = perf_counter_ns()
    server = subprocess.Popen([exe, "serve", metadata["instance"], "--idle-ms", str(IDLE_MS)],
                              creationflags=subprocess.CREATE_NO_WINDOW, stdin=subprocess.DEVNULL,
                              stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    metadata["pid"] = server.pid
    record(stream, metadata)
    sleep(2)
    require(server.poll() is None, "Server exited before status")
    result = status(exe, metadata["instance"], start)
    check_status(metadata, result)
    record(stream, result)
    for sample in counters.samples(server, start):
        record(stream, sample)
    remaining = 100 - (perf_counter_ns() - start - result["endNs"]) / SECOND
    exit_code = server.wait(timeout=remaining)
    record(stream, dict(exit=exit_code, observedExitNs=perf_counter_ns() - start))
    require(exit_code == 0, "Server failed")


def cpu(left, right):
    delta = right["kernel100ns"] - left["kernel100ns"] + right["user100ns"] - left["user100ns"]
    return 100 * (delta * 100) / ((right["ns"] - left["ns"]) * left["logical"])


def distribution(values):
    ordered = sorted(values)
    def percentile(p):
        return ordered[math.ceil(p * len(ordered) / 100) - 1]
    return dict(min=ordered[0], median=statistics.median(ordered),
                p95=percentile(95), p99=percentile(99), max=ordered[-1])


def summarize(samples, status_row, end):
    first, last = samples[0], samples[-1]
    require(len(samples) == INTERVALS + 1 and first["ns"] - status_row["endNs"] >= WARMUP * SECOND,
            "Incomplete series or missing warmup")
    for row in samples:
        require(all(type(value) is int and value >= 0 for value in row.values()), "Invalid counter")
        require(0 < row["private"] <= row["rss"] and row["commit"] > 0, "Missing memory counters")
        require(row["logical"] == first["logical"] > 0, "Logical capacity changed")
    rates = []
    for left, right in zip(samples, samples[1:]):
        require(right["ns"] - left["ns"] >= SECOND and right["kernel100ns"] >= left["kernel100ns"]
                and right["user100ns"] >= left["user100ns"], "Invalid time interval")
        rates.append(cpu(left, right))
    exit_ns = end["observedExitNs"]
    require(end["exit"] == 0 and last["ns"] < exit_ns <= status_row["endNs"] + 100 * SECOND,
            "Missing clean automatic exit")
    report = dict(seconds=(last["ns"] - first["ns"]) / SECOND,
                  exitAfterStatusSec=(exit_ns - status_row["endNs"]) / SECOND,
                  logical=first["logical"], statusErrors=0, exitErrors=0,
                  cpuHostPercent=distribution(rates), wholeHostPercent=cpu(first, last))
    for key in ("private", "commit", "rss"):
        report[key + "MiB"] = distribution([row[key] / MIB for row in samples])
    report["sampledPrivateWithin30MiB"] = report["privateMiB"]["max"] <= 30
    report["meanWithin0.2Percent"] = report["wholeHostPercent"] <= 0.2
    return report


def replay(path):
    reports = {}
    with path.open(encoding="utf-8") as stream:
        machine = decode(stream.readline())
        require(machine["cpu"] and machine["windows"], "No host details")
        hashes, instances = set(), set()
        for mode in MODES:
            header = decode(stream.readline())
            require(header["mode"] == mode and header["pid"] > 0 and header["idleMs"] == IDLE_MS,
                    "Wrong configuration")
            for name in (("exe", "dll") if mode == "managed" else ("exe",)):
                require(len(bytes.fromhex(header[name])) == 32, "Invalid binary hash")
            hashes.add(header["exe"])
            instances.add(guid(header["instance"]))
            status_row = decode(stream.readline())
            check_status(header, status_row)
            samples = [decode(stream.readline()) for _ in range(INTERVALS + 1)]
            reports[mode] = summarize(samples, status_row, decode(stream.readline()))
        require(not stream.read() and len(hashes) == len(instances) == 2, "Unexpected or repeated data")
    require(reports["managed"]["logical"] == reports["aot"]["logical"], "Different host capacities")
    print(json.dumps(reports, indent=2))


def main(args):
    if len(args) not in (1, 3):
        raise SystemExit("broker_idle.py [MANAGED_EXE AOT_EXE] REPORT_DIRECTORY")
    path = Path(args[-1]) / "idle.jsonl"
    if len(args) == 3:
        require(os.name == "nt" and c.sizeof(c.c_void_p) == 8, "Requires 64-bit Windows")
        executables = [Path(name).resolve(strict=True) for name in args[:2]]
        path.parent.mkdir()
        with path.open("x", encoding="utf-8") as stream:
            record(stream, host())
            for mode, exe in zip(MODES, executables):
                measure(stream, mode, exe)
    replay(path)


if __name__ == "__main__":
    main(sys.argv[1:])
