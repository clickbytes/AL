"""Paired M0/M5 measurements on private copies of published AL bundles."""
import argparse
from contextlib import ExitStack
from functools import cache
import gzip
import hashlib
import json
import math
import os
from pathlib import Path
import platform
import random
import shutil
import statistics
import subprocess
import tempfile
import time
import uuid

import psutil


VERSION = 1
SEED = 8678193
WARMUPS = 3
RESAMPLES = 5000
DESKTOP = "AL.Desktop.exe"
HOST = "AL.SessionHost.exe"
PROBE = "AL.SessionProbe.exe"
NATIVE = ("conpty.dll", "x64/OpenConsole.exe")
SCENARIOS = {"app": ("self-test", "probe"), "startup": ("cold", "warm"),
             "memory": ("memory",), "soak": ("soak",), "rpc": ("rpc",)}
FULL_PAIRS = {"app": 30, "startup": 30, "memory": 5, "soak": 1, "rpc": 10}
SESSIONS = {"self-test": 0, "probe": 2, "cold": 1, "warm": 1, "memory": 8, "soak": 8}


class InvalidTrial(ValueError):
    """Only these fixed diagnostic labels may be written to the public trace."""


def require(value, message):
    if not value:
        raise InvalidTrial(message)


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def inventory(bundle):
    paths = sorted(p for p in bundle.rglob("*") if p.is_file())
    hashes = {p.relative_to(bundle).as_posix(): sha(p) for p in paths}
    for name in (HOST, DESKTOP, *NATIVE):
        require(name in hashes, "missing_image")
    pins = (bundle / "session.images").read_text(encoding="utf-8-sig").splitlines()
    for name in (HOST, DESKTOP, PROBE):
        if name == PROBE and name not in hashes:
            continue
        require(f"{hashes[name]} {name}" in pins, "image_pin")
    return dict(files=hashes, bytes=sum(p.stat().st_size for p in paths),
                digest=hashlib.sha256(json.dumps(hashes, sort_keys=True).encode()).hexdigest())


def schedule(scenarios, pairs, seed):
    rng = random.Random(seed)
    for scenario in scenarios:
        # ControlMeasurements itself performs the three RPC warm-ups.
        for pair in range(0 if scenario == "rpc" else -WARMUPS, pairs):
            for arm in rng.choice(("AB", "BA")):
                yield scenario, pair, arm


def positive(value):
    require(type(value) in (float, int) and math.isfinite(value) and value > 0, "invalid_sample")
    return value


def valid_id(value):
    require(isinstance(value, str) and uuid.UUID(value).int, "invalid_id")
    return str(uuid.UUID(value))


def desktop_metrics(scenario, report):
    require(report["Passed"] is True and report["Error"] is None, "desktop_failed")
    rows = report["Shells"]
    if scenario == "self-test":
        require(not rows and report["SyntheticPixelsMatch"] is True, "pixels")
        return {"syntheticDrawMs": positive(report["SyntheticDrawMilliseconds"])}
    require(scenario == "probe" and [r["Shell"] for r in rows] == ["powershell", "cmd"], "shells")
    require(len({valid_id(r["Session"]) for r in rows}) == 2, "sessions")
    require(len({valid_id(r["Generation"]) for r in rows}) == 1, "generation")
    for row in rows:
        positive(row["FrameOffset"])
    return {r["Shell"] + "AckDrawMs": positive(r["DrawMilliseconds"]) for r in rows}


def desktop_result(row):
    require(row["startNs"] <= row["launchNs"] < row["exitNs"] and
            row["exitNs"] <= row.get("endNs", row["exitNs"]) and row["exit"] == 0, "desktop_clock")
    return dict(elapsedMs=(row["exitNs"] - row["launchNs"]) / 1e6,
                **desktop_metrics(row["scenario"], row["report"]))


def startup_result(row):
    begin = row["launchNs"]
    require(row["startNs"] <= begin <= row["mainNs"] <= row["promptNs"] <=
            row["readyNs"] <= row["observedNs"] <= row.get("endNs", row["observedNs"]), "startup_clock")
    return dict(firstPromptMs=(row["promptNs"] - begin) / 1e6, readyMs=(row["readyNs"] - begin) / 1e6)


@cache
def thread_api():
    # On Windows each psutil num_threads() walks the system process table.
    # Take that snapshot once for the whole tree, including the eight consoles.
    import ctypes as c
    from ctypes import wintypes as w

    class ProcessEntry(c.Structure):
        _fields_ = [("size", w.DWORD), ("usage", w.DWORD), ("pid", w.DWORD),
                    ("heap", c.c_size_t), ("module", w.DWORD), ("threads", w.DWORD),
                    ("parent", w.DWORD), ("priority", w.LONG), ("flags", w.DWORD),
                    ("image", w.WCHAR * 260)]

    kernel = c.WinDLL("kernel32", use_last_error=True)
    create = kernel.CreateToolhelp32Snapshot
    create.restype, create.argtypes = w.HANDLE, (w.DWORD, w.DWORD)
    first, following = kernel.Process32FirstW, kernel.Process32NextW
    first.argtypes = following.argtypes = (w.HANDLE, c.POINTER(ProcessEntry))
    kernel.CloseHandle.argtypes = (w.HANDLE,)
    return ProcessEntry, create, first, following, kernel.CloseHandle


def thread_counts():
    import ctypes as c
    ProcessEntry, create, first, following, close = thread_api()
    handle = create(2, 0)  # TH32CS_SNAPPROCESS
    if handle == c.c_void_p(-1).value:
        raise c.WinError(c.get_last_error())
    try:
        entry = ProcessEntry(size=c.sizeof(ProcessEntry))
        counts = {}
        available = first(handle, c.byref(entry))
        while available:
            counts[entry.pid] = entry.threads
            available = following(handle, c.byref(entry))
        if c.get_last_error() != 18:  # ERROR_NO_MORE_FILES
            raise c.WinError(c.get_last_error())
        return counts
    finally:
        close(handle)


def sample(process, role, counts):
    with process.oneshot():
        memory = process.memory_info()
        cpu = process.cpu_times()
        return dict(role=role, pid=process.pid, birth=process.create_time(), private=memory.private,
                    workingSet=memory.rss, cpuSeconds=cpu.user + cpu.system,
                    handles=process.num_handles(),
                    threads=counts[process.pid] if process.pid in counts else process.num_threads())


def snapshot(desktop, owner):
    rows = []
    counts = thread_counts()
    for process, role in ((desktop, "desktop"), (owner, "host")):
        if process is not None:
            try:
                rows.append(sample(process, role, counts))
            except psutil.NoSuchProcess:
                pass
    if owner is not None:
        for child in owner.children(recursive=True):
            try:
                rows.append(sample(child, "descendant", counts))
            except psutil.NoSuchProcess:
                pass
    return dict(ns=time.perf_counter_ns(), processes=rows)


def finish(child):
    if child.poll() is None:
        child.kill()
        child.wait(timeout=10)


def launch(stack, bundle, env, image, *args):
    child = subprocess.Popen([bundle / image, *args], cwd=bundle, env=env,
                             creationflags=subprocess.CREATE_NO_WINDOW, stdin=subprocess.DEVNULL,
                             stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    stack.callback(finish, child)
    return child


def stop_owned(owner):
    # psutil checks PID reuse before killing. Only the authenticated child of
    # our private Desktop process is registered for fallback cleanup.
    if owner.is_running():
        try:
            owner.kill()
            owner.wait(timeout=10)
        except psutil.NoSuchProcess:
            pass


def find_owner(stack, bundle, desktop, row):
    try:
        children = desktop.children()
    except psutil.NoSuchProcess:
        return None
    owners = []
    for child in children:
        if child.name().lower() == HOST.lower() and Path(child.exe()).samefile(bundle / HOST):
            stack.callback(stop_owned, child)
            owners.append(child)
    if not owners:
        return None
    require(len(owners) == 1, "duplicate_owner")
    instance = valid_id(owners[0].environ()["AL_SESSION_INSTANCE"])
    if row["scenario"] == "probe":
        # Desktop.Main deliberately replaces AL_SESSION_INSTANCE for --probe.
        row["instance"] = instance
    else:
        require(instance == row["instance"], "foreign_instance")
    return owners[0]


def desktop_trial(stack, bundle, folder, env, row):
    scenario = row["scenario"]
    report = folder / "result.json"
    start = time.perf_counter_ns()
    gui = launch(stack, bundle, env, DESKTOP, "--" + scenario, report)
    desktop = psutil.Process(gui.pid)
    owner = None
    while gui.poll() is None:
        if time.perf_counter_ns() - start > 60_000_000_000:
            raise TimeoutError("desktop")
        if scenario == "probe" and owner is None:
            owner = find_owner(stack, bundle, desktop, row)
        row["samples"].append(snapshot(desktop, owner))
        try:
            gui.wait(timeout=.025)
        except subprocess.TimeoutExpired:
            pass
    end = time.perf_counter_ns()
    row["exit"] = gui.returncode
    require(gui.returncode == 0, "desktop_exit")
    roles = {p["role"] for s in row["samples"] for p in s["processes"]}
    require("desktop" in roles, "missing_desktop_samples")
    if scenario == "probe":
        require(owner is not None and {"host", "descendant"} <= roles, "missing_owner_samples")
        require(owner.wait(timeout=12) == 0, "owner_exit")
    data = json.loads(report.read_bytes())
    desktop_metrics(scenario, data)
    row.update(launchNs=start, exitNs=end, report=dict(
        Passed=True, Error=None, SyntheticPixelsMatch=data.get("SyntheticPixelsMatch"),
        SyntheticDrawMilliseconds=data.get("SyntheticDrawMilliseconds"),
        Shells=[{k: shell[k] for k in ("Shell", "Session", "Generation", "FrameOffset", "DrawMilliseconds")}
                for shell in data["Shells"]]))
    return desktop_result(row)


def ready(path, process, timeout=30):
    end = time.monotonic() + timeout
    while not path.exists():
        require(process.poll() is None, "early_exit")
        if time.monotonic() >= end:
            raise TimeoutError("not_ready")
        time.sleep(.01)


def start_owner(stack, bundle, env):
    child = launch(stack, bundle, env, HOST)
    time.sleep(.3)
    require(child.poll() is None, "owner_start")
    return child


def identities(processes):
    return {(p.pid, p.create_time()) for p in processes}


def owner_baseline(owner, row):
    # CREATE_NO_WINDOW can start an OS console host before AL creates any
    # terminal. Accept only that specific image and preserve its PID and birth.
    deadline = time.monotonic() + 2.5
    initial = owner.children(recursive=True)
    while not initial and time.monotonic() < deadline:
        # A cold image may still be starting. No terminal client is allowed
        # to run until this snapshot is frozen.
        time.sleep(.05)
        initial = owner.children(recursive=True)
    conhost = Path(os.environ["SystemRoot"]) / "System32" / "conhost.exe"
    require(len(initial) <= 1 and all(p.ppid() == owner.pid and Path(p.exe()).samefile(conhost)
                                       for p in initial), "unexpected_initial_tree")
    row["ownerBaseline"] = [dict(pid=p.pid, birth=p.create_time(), image="conhost.exe") for p in initial]
    return initial


def require_released(owner, baseline, terminals):
    expected = identities(baseline)
    end = time.monotonic() + 5
    while True:
        if identities(owner.children(recursive=True)) == expected and not any(p.is_running() for p in terminals):
            return
        require(time.monotonic() < end, "orphan_process")
        time.sleep(.05)


def require_owner_exit(host, baseline):
    require(host.wait(timeout=12) == 0, "owner_exit")
    if baseline:
        _, alive = psutil.wait_procs(baseline, timeout=5)
        require(not alive, "owner_child_survived")


def startup_trial(stack, bundle, folder, env, row):
    warm = start_owner(stack, bundle, env) if row["scenario"] == "warm" else None
    report = folder / "start.json"
    begin = time.perf_counter_ns()
    gui = launch(stack, bundle, env, DESKTOP, "--perf", "start", report)
    desktop = psutil.Process(gui.pid)
    ready(folder / "start.json.ready", gui)
    observed = time.perf_counter_ns()
    owner = psutil.Process(warm.pid) if warm else find_owner(stack, bundle, desktop, row)
    require(owner is not None, "missing_owner")
    row["samples"].append(snapshot(desktop, owner))
    require(gui.wait(timeout=15) == 0, "desktop_exit")
    data = json.loads(report.read_bytes())
    require(data["Passed"] is True and data["Mode"] == "start" and data["ProcessId"] == gui.pid and
            data["OwnerProcessId"] == owner.pid and valid_id(data["Instance"]) == row["instance"], "startup_identity")
    valid_id(data["Generation"])
    main, prompt, ready_ns = [data[k] * 10**9 // positive(data["Frequency"])
                              for k in ("MainTick", "PromptTick", "ReadyTick")]
    row.update(launchNs=begin, mainNs=main, promptNs=prompt, readyNs=ready_ns, observedNs=observed)
    require((warm or owner).wait(timeout=12) == 0, "owner_exit")
    return startup_result(row)


def hold_report(path, gui):
    end = time.monotonic() + 35
    while time.monotonic() < end:
        require(gui.poll() is None, "hold_exit")
        try:
            data = json.loads(path.read_bytes())
        except (FileNotFoundError, PermissionError, json.JSONDecodeError):
            time.sleep(.05)
            continue
        require(data["Mode"] == "hold" and data["Passed"] is True and data["CanWrite"] is True, "hold_failed")
        valid_id(data["Generation"])
        valid_id(data["Session"])
        return data
    raise TimeoutError("hold")


def memory_trial(stack, bundle, folder, env, row):
    host = start_owner(stack, bundle, env)
    owner = psutil.Process(host.pid)
    baseline = owner_baseline(owner, row)
    report = folder / "hold.json"
    gui = launch(stack, bundle, env, DESKTOP, "--lifecycle", "hold", report)
    desktop = psutil.Process(gui.pid)
    before = hold_report(report, gui)
    require(before["OwnerProcessId"] == host.pid, "foreign_owner")
    shell = psutil.Process(before["ProcessId"])
    require(shell.ppid() == owner.pid and shell.name().casefold() == "cmd.exe", "wrong_shell")
    require(any(Path(p.exe()).samefile(bundle / "TerminalFixture.exe") for p in shell.children()), "wrong_fixture")
    row["before"] = snapshot(desktop, owner)
    signal = folder / "control" / "release"
    signal.parent.mkdir()
    extra = launch(stack, bundle, dict(env, AL_MEASURE_SIGNAL=str(signal)), PROBE, "hold-seven")
    ready(signal.with_suffix(".ready"), extra)
    terminals = [p for p in owner.children(recursive=True) if p not in baseline]
    require(sum(c.name().lower() == "cmd.exe" for c in terminals) == 8, "terminal_count")
    require(sum(Path(c.exe()).samefile(bundle / "x64/OpenConsole.exe") for c in terminals) == 8, "console_count")
    begin = time.monotonic() + row["settleSeconds"]
    for second in range(row["seconds"] + 1):
        delay = begin + second - time.monotonic()
        if delay > 0:
            time.sleep(delay)
        require(all(p.poll() is None for p in (host, gui, extra)), "unexpected_exit")
        row["samples"].append(snapshot(desktop, owner))

    signal.touch(exist_ok=False)
    require(extra.wait(timeout=35) == 0, "release_seven")
    returned = folder / "return.json"
    client = launch(stack, bundle, dict(env, AL_TEST_EXPECTED_SESSION=before["Session"]),
                    DESKTOP, "--lifecycle", "return", returned)
    require(client.wait(timeout=45) == 0, "return_exit")
    after = json.loads(returned.read_bytes())
    require(after["Passed"] is True and after["Mode"] == "return" and
            all(before[k] == after[k] for k in ("Generation", "Session", "ProcessId", "StartedUtcTicks",
                                                "OwnerProcessId", "OwnerStartedUtcTicks")) and
            all(after[k] > before[k] for k in ("Counter", "Epoch", "Offset")), "return_identity")
    require_released(owner, baseline, terminals)
    row["after"] = snapshot(desktop, owner)
    require(gui.poll() is None, "hold_exit")
    finish(gui)  # --lifecycle hold intentionally remains open after the terminal closes.
    require_owner_exit(host, baseline)
    return memory_result(row, psutil.cpu_count())


def memory_metrics(samples, seconds, logical, *, extended=False):
    require(len(samples) == seconds + 1 and seconds >= 1 and logical > 0, "sample_count")
    duration = (samples[-1]["ns"] - samples[0]["ns"]) / 1e9
    require(abs(duration - seconds) < .5, "sampling_duration")
    for left, right in zip(samples, samples[1:]):
        require(.5e9 < right["ns"] - left["ns"] < 1.5e9, "sampling_gap")
    metrics = {}
    for role in ("desktop", "host", "descendant"):
        groups = [[p for p in s["processes"] if p["role"] == role] for s in samples]
        identities = [{(p["pid"], p["birth"]) for p in group} for group in groups]
        require(all(ids == identities[0] for ids in identities) and
                (len(identities[0]) >= 8 if role == "descendant" else len(identities[0]) == 1), "changed_tree")
        private = [sum(p["private"] for p in group) / 2**20 for group in groups]
        cpu = [sum(p["cpuSeconds"] for p in group) for group in groups]
        metrics[role + "PrivateMiB"] = statistics.median(private)
        metrics[role + "GrowthMiB"] = private[-1] - private[0]
        metrics[role + "PeakMiB"] = max(private)
        metrics[role + "CpuPercent"] = 100 * (cpu[-1] - cpu[0]) / (logical * duration)
        if extended:
            for key, label in (("handles", "Handles"), ("threads", "Threads")):
                metrics[role + label] = statistics.median(sum(p[key] for p in group) for group in groups)
            # A sum of process working sets would double-count shared pages.
            if role != "descendant":
                metrics[role + "WorkingSetMiB"] = statistics.median(group[0]["workingSet"] for group in groups) / 2**20
    return metrics


def memory_result(row, logical):
    metrics = memory_metrics(row["samples"], row["seconds"], logical, extended=True)
    def keys(group):
        return {(p["pid"], p["birth"]) for p in group if p["role"] == "descendant"}

    baseline = {(p["pid"], p["birth"]) for p in row["ownerBaseline"]}
    after = row["after"]["processes"]
    require(len(baseline) <= 1 and keys(after) == baseline and
            baseline <= keys(row["before"]["processes"]) and
            baseline <= keys(row["samples"][0]["processes"]), "post_close_tree")
    for role in ("desktop", "host"):
        process, = [p for p in after if p["role"] == role]
        require(any((p["pid"], p["birth"], p["role"]) == (process["pid"], process["birth"], role)
                    for p in row["samples"][0]["processes"]), "post_close_identity")
        metrics[role + "AfterCloseMiB"] = process["private"] / 2**20
    return metrics


RPC_COUNTS = {"create": 30, "attach": 30, "take": 30, "detach": 30, "claim": 30,
              "close": 30, "close_and_release": 30, "resources": 100, "resources.cpu": 30,
              "echo": 10, "list_1": 1, "list_4": 1, "list_8": 1, "pty_1MiB": 1, "pty_16MiB": 1}


def rpc_values(records):
    values = {name: [] for name in RPC_COUNTS}
    for record in records:
        require(set(record) == {"operation", "ms", "bytes", "count"}, "rpc_schema")
        name = record["operation"]
        require(name in RPC_COUNTS, "rpc_operation")
        require(type(record["count"]) is int and record["count"] == (50 if name.startswith("list_") else 1),
                "rpc_count")
        # TerminalMeasurements writes whole 80-byte lines, never a partial line.
        size = {"pty_1MiB": 1, "pty_16MiB": 16}.get(name, 0) * 2**20 // 80 * 80
        require(type(record["bytes"]) is int and record["bytes"] == size, "rpc_payload")
        values[name].append(positive(record["ms"]))
    require(all(len(values[name]) == count for name, count in RPC_COUNTS.items()), "rpc_incomplete")
    return values


def rpc_trial(stack, bundle, folder, env, row):
    host = start_owner(stack, bundle, env)
    owner = psutil.Process(host.pid)
    baseline = owner_baseline(owner, row)
    # Do not poll process counters during the short command samples.
    output = folder / "operations.jsonl"
    with output.open("xb") as stream:
        probe = subprocess.Popen([bundle / PROBE, "measure"], cwd=bundle, env=env,
                                 creationflags=subprocess.CREATE_NO_WINDOW, stdin=subprocess.DEVNULL,
                                 stdout=stream, stderr=subprocess.DEVNULL)
        stack.callback(finish, probe)
        row["exit"] = probe.wait(timeout=660)
    require(output.stat().st_size <= 256 * 1024, "rpc_output_size")
    records = [json.loads(line) for line in output.read_bytes().splitlines()]
    require(row["exit"] == 0, "rpc_exit")
    values = rpc_values(records)
    row["operations"] = records
    require_released(owner, baseline, [])
    require_owner_exit(host, baseline)
    return {name: len(samples) for name, samples in values.items()}


def trial(bundle, root, metadata, scenario, pair, arm):
    psutil.cpu_percent(None)
    row = dict(version=VERSION, mode=metadata["mode"], pair=pair, arm=arm, scenario=scenario,
               operation=scenario, sessions=[1, 4, 8] if scenario == "rpc" else SESSIONS[scenario],
               image=metadata["images"][arm]["files"][PROBE if scenario == "rpc" else DESKTOP],
               instance=str(uuid.uuid4()),
               startNs=time.perf_counter_ns(), samples=[])
    try:
        with tempfile.TemporaryDirectory(dir=root) as work, ExitStack() as stack:
            env = dict(os.environ, AL_SESSION_INSTANCE=row["instance"], TEMP=work, TMP=work)
            measure = desktop_trial
            if scenario in ("cold", "warm"):
                measure = startup_trial
            elif scenario == "rpc":
                measure = rpc_trial
            elif scenario in ("memory", "soak"):
                measure = memory_trial
                short = metadata["profile"] == "pilot" or pair < 0
                row["seconds"] = 5 if short else 600 if scenario == "memory" else 3600
                row["settleSeconds"] = 2 if short else 30
            row["metrics"] = measure(stack, bundle, Path(work), env, row)
        row["result"] = "ok"
    except (TimeoutError, psutil.TimeoutExpired, subprocess.TimeoutExpired):
        row["result"] = "timeout"
    except Exception as error:
        # Never retain shell output, environment, paths or arbitrary error text.
        row.update(result="failed", error=str(error) if isinstance(error, InvalidTrial) else type(error).__name__)
    row["endNs"] = time.perf_counter_ns()
    row["machineCpuPercent"] = psutil.cpu_percent(None)
    return row


def percentile(values, fraction):
    # Nearest rank. The median below averages the middle pair for even counts.
    return sorted(values)[math.ceil(len(values) * fraction) - 1]


def describe(values):
    return {"n": len(values), "median": statistics.median(values), "p95": percentile(values, .95),
            **({"p99": percentile(values, .99)} if len(values) >= 1000 else {"max": max(values)})}


def compare(pairs, seed, control, *, statistic="p95", relative=.05, absolute=20, higher_better=False):
    def flatten(values):
        return [v for block in values for v in block] if isinstance(values[0], list) else values

    def estimate(blocks):
        a, b = zip(*blocks)
        stat = statistics.median if statistic == "median" else lambda x: percentile(x, .95)
        left, right = stat(flatten(a)), stat(flatten(b))
        return left, right, right - left

    left, right, delta = estimate(pairs)
    rng = random.Random(seed)
    draws = [estimate(rng.choices(pairs, k=len(pairs))) for _ in range(RESAMPLES)]
    changes = [d for _, _, d in draws]
    margin = [(abs(d) if control else -d if higher_better else d) - max(relative * a, absolute)
              for a, _, d in draws]
    low, high = percentile(margin, .025), percentile(margin, .975)
    decision = "pass" if high <= 0 else "regression" if low > 0 and not control else "inconclusive"
    return dict(A=describe(flatten([a for a, _ in pairs])), B=describe(flatten([b for _, b in pairs])),
                pairs=len(pairs), higherBetter=higher_better,
                statistic=statistic, delta=delta, percent=100 * delta / left if left else None,
                deltaCI95=[percentile(changes, .025), percentile(changes, .975)],
                threshold=max(relative * left, absolute), marginCI95=[low, high], decision=decision)


def compare_rpc(blocks, meta):
    result = {}
    for name in RPC_COUNTS:
        pairs = [(block["A"][name], block["B"][name]) for block in blocks.values()]
        options = {"relative": .10, "absolute": 1}
        if name == "create":
            options = {"relative": .05, "absolute": 20}
        elif name == "echo":
            options = {"relative": .05, "absolute": 2}
        timing = compare(pairs, meta["seed"], meta["control"], **options)
        sessions = int(name[-1]) if name.startswith("list_") else 1
        timing.update(sessions=sessions, unit="ms")
        if name.startswith(("list_", "pty_")):
            # A list batch reports 50 calls together. It is not 50 independent
            # latency observations. PTY is judged on actual bytes per second.
            timing.update(decision="descriptive", unit="msPerBatch" if name.startswith("list_") else "ms")
            for key in ("marginCI95", "threshold"):
                del timing[key]
            size = 50 if name.startswith("list_") else (1 if name == "pty_1MiB" else 16) * 2**20 // 80 * 80
            rates = [(size * 1000 / a[0], size * 1000 / b[0]) for a, b in pairs]
            rate = compare(rates, meta["seed"], meta["control"], statistic="median", relative=.03,
                           absolute=0, higher_better=True)
            rate.update(sessions=sessions, unit="calls/s" if size == 50 else "bytes/s")
            if size == 50:
                rate.update(decision="descriptive")
                for key in ("marginCI95", "threshold"):
                    del rate[key]
            result[name + ".throughput"] = rate
        result[name] = timing
    return result


def compare_memory(scenario, name, pairs, meta):
    # One value per whole run. The deterministic counter emits ticks, so the
    # CPU readings are descriptive, not a no-load CPU measurement.
    primary = name.startswith(("desktop", "host"))
    if scenario == "memory" and primary and name.endswith("PrivateMiB"):
        return compare(pairs, meta["seed"], meta["control"], statistic="median", absolute=3)
    if scenario == "soak":
        left, right = pairs[0]
        result = dict(A=left, B=right, delta=right - left, decision="descriptive")
        if primary and name.endswith("GrowthMiB") and meta["profile"] == "full":
            passes = abs(right - left) <= 2 if meta["control"] else right - left <= 2
            result.update(threshold=2, decision="pass" if passes else
                          "inconclusive" if meta["control"] else "regression")
        return result
    left, right = zip(*pairs)
    return dict(A=describe(left), B=describe(right), decision="descriptive")


def analyze(meta, rows):
    require(meta["pairs"] > 0 and meta["scenarios"] and meta["seed"] == SEED and
            meta["control"] == (meta["images"]["A"] == meta["images"]["B"]), "bad_header")
    if meta.get("rawCounters"):
        suite = next((name for name, cases in SCENARIOS.items() if tuple(meta["scenarios"]) == cases), None)
        require(suite and meta["profile"] in ("pilot", "full") and meta["mode"] in ("managed", "aot") and
                meta["warmups"] == WARMUPS and meta["resamples"] == RESAMPLES and
                meta["pairs"] == (FULL_PAIRS[suite] if meta["profile"] == "full" or suite == "soak" else 3),
                "invalid_plan")
    planned = list(schedule(meta["scenarios"], meta["pairs"], meta["seed"]))
    require(meta["version"] == VERSION and len(rows) == len(planned), "incomplete_run")
    unique = set()
    grouped = {}
    failures = []
    for row, key in zip(rows, planned):
        scenario, pair, arm = key
        require((row["scenario"], row["pair"], row["arm"]) == key, "pair_order")
        require(row["version"] == VERSION and row["mode"] == meta["mode"] and
                row["image"] == meta["images"][arm]["files"][PROBE if scenario == "rpc" else DESKTOP],
                "mixed_builds")
        instance = valid_id(row["instance"])
        require(instance not in unique and row["endNs"] > row["startNs"], "invalid_trial")
        unique.add(instance)
        if row["result"] != "ok":
            failures.append([*key, row["result"]])
        else:
            if scenario == "rpc":
                require(row["exit"] == 0 and row["metrics"] == RPC_COUNTS, "rpc_exit")
                grouped.setdefault("rpc", {}).setdefault(pair, {})[arm] = rpc_values(row["operations"])
                continue
            if meta.get("rawCounters"):
                require(row["operation"] == scenario and row["sessions"] == SESSIONS[scenario], "scenario_identity")
                if scenario in ("memory", "soak"):
                    short = meta["profile"] == "pilot" or pair < 0
                    require(row["seconds"] == (5 if short else 600 if scenario == "memory" else 3600),
                            "duration_mismatch")
                    recalculated = memory_result(row, meta["logical"])
                elif scenario in ("cold", "warm"):
                    recalculated = startup_result(row)
                else:
                    recalculated = desktop_result(row)
                require(recalculated == row["metrics"], "metric_replay")
            elif scenario in ("memory", "soak"):
                metrics = (memory_result(row, meta["logical"]) if "ownerBaseline" in row else
                           memory_metrics(row["samples"], row["seconds"], meta["logical"]))
                require(metrics == row["metrics"], "memory_replay")
            else:
                for value in row["metrics"].values():
                    positive(value)
            if pair >= 0:
                grouped.setdefault(scenario, {}).setdefault(pair, {})[arm] = row["metrics"]
    if failures:
        return dict(decision="failed", failures=failures)
    metrics = {}
    for scenario, blocks in grouped.items():
        if scenario == "rpc":
            metrics.update(compare_rpc(blocks, meta))
            continue
        keys = set(blocks[0]["A"])
        require(keys and all(set(m) == keys for b in blocks.values() for m in b.values()), "metric_set")
        for name in sorted(keys):
            pairs = [(b["A"][name], b["B"][name]) for b in blocks.values()]
            if scenario in ("memory", "soak"):
                result = compare_memory(scenario, name, pairs, meta)
            else:
                result = compare(pairs, meta["seed"], meta["control"])
            metrics[scenario + "." + name] = result
    decisions = {m["decision"] for m in metrics.values()}
    status = ("regression" if "regression" in decisions else "inconclusive"
              if "inconclusive" in decisions or "pass" not in decisions else "pass")
    return dict(decision=status, metrics=metrics, control=meta["control"], profile=meta["profile"])


def replay(path):
    opener = gzip.open if path.suffix == ".gz" else open
    with opener(path, "rt", encoding="utf-8") as stream:
        meta = json.loads(next(stream))
        return analyze(meta, [json.loads(line) for line in stream])


def run(args):
    require(os.name == "nt", "windows_required")
    bundles = {"A": args.a.resolve(strict=True), "B": (args.b or args.a).resolve(strict=True)}
    out = args.out.resolve()
    require(all(not out.is_relative_to(p) for p in bundles.values()), "output_inside_bundle")
    images = {arm: inventory(bundle) for arm, bundle in bundles.items()}
    for name in NATIVE:
        require(images["A"]["files"][name] == images["B"]["files"][name], "native_mismatch")
    if args.suite != "app":
        for name in (PROBE, "TerminalFixture.exe"):
            require(name in images["A"]["files"] and name in images["B"]["files"], "lab_required")
        require(images["A"]["files"]["TerminalFixture.exe"] == images["B"]["files"]["TerminalFixture.exe"],
                "fixture_mismatch")
        require(images["A"]["files"][PROBE] == images["B"]["files"][PROBE], "different_probe")
    meta = dict(version=VERSION, tool=sha(Path(__file__)), images=images, rawCounters=True,
                control=images["A"] == images["B"], scenarios=SCENARIOS[args.suite],
                mode=args.mode, profile=args.profile, seed=SEED, warmups=WARMUPS, resamples=RESAMPLES,
                warmupSource="probe" if args.suite == "rpc" else "runner",
                pairs=FULL_PAIRS[args.suite] if args.profile == "full" or args.suite == "soak" else 3,
                platform=platform.platform(),
                logical=psutil.cpu_count(), psutil=psutil.__version__,
                preflightCpuPercent=psutil.cpu_percent(interval=1))
    out.mkdir(parents=True, exist_ok=False)
    raw = out / "measurements.jsonl"
    with tempfile.TemporaryDirectory(dir=out) as private, raw.open("x", encoding="utf-8") as log:
        print(json.dumps(meta), file=log, flush=True)
        copies = {}
        for arm, original in bundles.items():
            copies[arm] = shutil.copytree(original, Path(private) / arm)
            require(inventory(copies[arm]) == images[arm], "copy_mismatch")
        for scenario, pair, arm in schedule(meta["scenarios"], meta["pairs"], SEED):
            row = trial(copies[arm], private, meta, scenario, pair, arm)
            print(json.dumps(row, allow_nan=False), file=log, flush=True)
            print(scenario, pair, arm, row["result"], row.get("error", ""), flush=True)
    with raw.open("rb") as source, gzip.open(raw.with_suffix(".jsonl.gz"), "xb") as target:
        shutil.copyfileobj(source, target)
    result = replay(raw)
    (out / "summary.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="action", required=True)
    collect = commands.add_parser("run")
    collect.add_argument("a", type=Path)
    collect.add_argument("out", type=Path)
    collect.add_argument("--b", type=Path, help="Omit for A/A control")
    collect.add_argument("--suite", choices=SCENARIOS, default="app")
    collect.add_argument("--mode", choices=("aot", "managed"), default="aot")
    collect.add_argument("--profile", choices=("pilot", "full"), default="pilot")
    commands.add_parser("analyze").add_argument("raw", type=Path)
    args = parser.parse_args()
    result = run(args) if args.action == "run" else replay(args.raw)
    print(json.dumps(result, indent=2))
    return {"pass": 0, "inconclusive": 2, "regression": 3, "failed": 1}[result["decision"]]


if __name__ == "__main__":
    raise SystemExit(main())
