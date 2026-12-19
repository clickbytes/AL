"""One report per run, including failed experiments. Stop if cleanup is uncertain."""
import base64
import hashlib
import json
from statistics import median
import subprocess
import sys

from validation import check_refusal


def save(path, data):
    with path.open("x", encoding="utf-8") as file:
        json.dump(data, file, ensure_ascii=False, indent=2)
        file.write("\n")


def verify(script, log, *args):
    with log.open("xb") as stream:
        subprocess.run([sys.executable, "-B", script, *args], stdout=stream, stderr=subprocess.STDOUT,
                       timeout=300, check=True)


def capture(exe, shell, path, *args):
    run = subprocess.run([exe, *args, shell], capture_output=True, timeout=55)
    path.write_bytes(run.stdout)
    if run.stderr:
        path.with_suffix(".stderr").write_bytes(run.stderr)
    data = json.loads(run.stdout)
    if args and args[0] == "--measure":
        if data.get("mode") != args[1] or data.get("activeAfter") != 0:
            raise RuntimeError(f"Unconfirmed measurement or cleanup in {path.name}")
        if (data.get("rootExitCode"), data.get("childExitCode")) != (79, 79):
            raise RuntimeError(f"Unconfirmed process exit in {path.name}")
    if run.stderr or run.returncode != 0 or data.get("status") != "PASS":
        if (args == ("--measure", "memory-detail") and data.get("status") == "FAIL"
                and run.returncode == 1 and not run.stderr):
            check_refusal(data)
            print("GOV-03 FAIL", data["failure"], flush=True)
            return data
        raise RuntimeError(f"Probe failed in {path.name}, stopped")
    print(path.stem, "PASS", flush=True)
    return data


def replay_ipc(exe, verifier, log):
    seed = log / "pty.json"
    # IT-0003 pty-01.json, original ConPTY bytes.
    payload = base64.b64decode(json.loads(seed.read_bytes())["Tui"], validate=True)
    if hashlib.sha256(payload).hexdigest() != "5dbe7e021ae1b03098953216bd73c8e659a42bc023833159bfce1403f4306d30":
        raise ValueError("TUI payload differs from the IT-0003 baseline")
    ipc = log / "ipc"
    ipc.mkdir()
    for i, mode in enumerate(["local", "pipe", "pipe", "local", "local", "pipe"]):
        trial = str(1 + i // 2)
        run = subprocess.run([exe, mode, seed, trial], capture_output=True, timeout=60)
        with (ipc / f"{i}-{mode}-{trial}.log").open("xb") as f:
            f.write(run.stdout + run.stderr)
            f.write(f"Exit {run.returncode} | replay\n".encode())
        run.check_returncode()
        if run.stderr:
            raise RuntimeError("Unexpected IPC diagnostic")
    verify(verifier, ipc / "verify.log", ipc, seed)
    print("IPC x6 PASS", flush=True)


def cpu_series(exe, shell, log):
    rates = {5: [], 15: []}
    for i, cap in enumerate([5, 15, 15, 5, 5, 15], start=1):
        run = capture(exe, shell, log / f"{i}-cpu{cap}.json", "--measure", f"cpu{cap}")
        samples = run["cpu"]["samples"]
        first, last = samples[0], samples[-1]
        span = last["elapsed100ns"] - first["elapsed100ns"]
        if first["elapsed100ns"] < 20_000_000 or span < 100_000_000:
            raise ValueError("CPU window too short")
        used = sum(last[k] - first[k] for k in ("user100ns", "kernel100ns"))
        pct = used * 100 / (span * run["logicalProcessors"])
        if not (0 < pct <= cap + 2 and last["counter"] > first["counter"]
                and abs(run["cpu"]["meanPercent"] - pct) < 1e-8
                and all(s["active"] == 2 for s in samples)):
            raise ValueError("CPU samples inconsistent")
        rates[cap].append(pct)
    gap = median(rates[15]) - median(rates[5])
    return {"rates": rates, "differencePoints": gap, "comparison": "PASS" if gap >= 3 else "INCONCLUSIVE"}
