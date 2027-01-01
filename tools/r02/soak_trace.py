"""Check continuity and summarize like-for-like phases of isolated Desktop lifetimes."""

import ctypes
import math
import statistics
import uuid


_METRICS = ("private_bytes", "working_set", "handles", "threads")
_ROLES = ("desktop", "host", "shell", "worker")


def _check(condition, detail):
    if not condition:
        raise ValueError(detail)


def cycle(lines, seconds, terminals, previous=None):
    _check(len(lines) > 2 and lines[-1] == "PASS", "incomplete probe")
    kind, pid, birth, generation, session, shell, started, epoch = lines[0].split()
    identity = [int(pid), int(birth), uuid.UUID(generation).hex, uuid.UUID(session).hex,
                int(shell), int(started)]
    _check(kind == "LIVE" and int(epoch) > 0 and min(int(pid), int(birth), int(shell), int(started)) > 0,
           "missing writer identity")
    if previous:
        _check(identity == previous["identity"], "different process or session after restart")
        _check(int(epoch) > previous["epoch"], "writer generation did not advance")
    readings = {(phase, role): [] for phase in ("active", "idle") for role in _ROLES}
    components = {}
    timestamps = []
    draws = {}
    for line in lines[1:-1]:
        fields = line.split()
        if fields[0] == "DRAW":
            _, step, latency = fields
            ms = float(latency)
            _check(int(step) not in draws and math.isfinite(ms) and ms >= 0, "invalid interaction")
            draws[int(step)] = ms
            continue
        kind, when, phase, role, process, start, *metrics = fields
        values = list(map(int, metrics))
        _check(kind == "SAMPLE" and (phase, role) in readings and len(values) == 4 and min(values) >= 0,
               "invalid resource sample")
        timestamps.append(int(when))
        key = int(process), int(start)
        _check(components.setdefault(key, role) == role, "ambiguous process")
        readings[phase, role].append(values)
    _check(components.get(tuple(identity[:2])) == "host" and components.get(tuple(identity[-2:])) == "shell",
           "wrong sampled owner")
    _check(len(components) == terminals + 2 and timestamps[-1] > timestamps[0] and
           list(components.values()).count("worker") == terminals - 1, "incomplete process inventory")
    _check(all(len(rows) for rows in readings.values()), "missing active or idle phase")
    for phase in ("active", "idle"):
        samples = len(readings[phase, "host"])
        for role in _ROLES:
            expected = samples * (terminals - 1 if role == "worker" else 1)
            _check(len(readings[phase, role]) == expected, "incomplete resource sample")
    expected = seconds - min(30, seconds // 3)
    _check(draws and min(draws) >= 0 and max(draws) < expected, "missing or unexpected draws")
    medians = {f"{phase}.{role}": dict(zip(_METRICS, map(statistics.median, zip(*rows))))
               for (phase, role), rows in readings.items()}
    return {"identity": identity, "epoch": int(epoch), "processes": sorted(components),
            "first_utc_ticks": timestamps[0], "last_utc_ticks": timestamps[-1],
            "draws": len(draws), "missed_steps": expected - len(draws),
            "draw_p95_ms": sorted(draws.values())[math.ceil(.95 * len(draws)) - 1],
            "medians": medians}


def trends(cycles):
    """Compare equal small windows after warm-up. A positive delta alone cannot identify a leak."""
    if len(cycles) < 7:
        return {}
    result = {}
    for key in cycles[0]["medians"]:
        for name in _METRICS:
            series = [item["medians"][key][name] for item in cycles[1:]]
            first = statistics.median(series[:3])
            last = statistics.median(series[-3:])
            result[f"{key}.{name}"] = {"first": first, "last": last, "delta": last - first,
                                       "rising_intervals": sum(b > a for a, b in zip(series, series[1:]))}
    return result


def same_process(pid, started):
    """Inspect only the PIDs recorded by the probe. Never signal or terminate them."""
    api = ctypes.WinDLL("kernel32", use_last_error=True)
    api.OpenProcess.restype = ctypes.c_void_p
    process = api.OpenProcess(0x1000 | 0x100000, False, pid)  # query limited information and synchronize
    if not process:
        if ctypes.get_last_error() == 87:  # no process with this ID
            return False
        raise ctypes.WinError(ctypes.get_last_error())
    handle = ctypes.c_void_p(process)
    try:
        times = [ctypes.c_ulonglong() for _ in range(4)]
        if not api.GetProcessTimes(handle, *(ctypes.byref(t) for t in times)):
            raise ctypes.WinError(ctypes.get_last_error())
        state = api.WaitForSingleObject(handle, 0)
        if state not in (0, 258):
            raise ctypes.WinError(ctypes.get_last_error())
        return times[0].value + 504911232000000000 == started and state == 258
    finally:
        api.CloseHandle(handle)
