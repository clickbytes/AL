"""Run M0/M5 serially. Preserve each attempt, including inconclusive control runs."""
import argparse
import json
from pathlib import Path
import subprocess
import sys
import time

import psutil

if __package__:
    from . import moduleapps as m
else:
    import moduleapps as m


TOOLS = Path(__file__).parent
SUITES = ("rpc", "memory", "pressure", "startup", "app", "soak")


def command(suite, mode, a, b, out, *, control=False, pilot=False):
    if suite == "pressure":
        return [sys.executable, "-B", "-u", TOOLS / "pressure.py", a, b, out, "--mode", mode]
    args = [sys.executable, "-B", "-u", TOOLS / "moduleapps.py", "run", a, out,
            "--suite", suite, "--profile", "pilot" if control or pilot else "full", "--mode", mode]
    return args if control else [*args, "--b", b]


def preflight(log, limit, wait):
    deadline = time.monotonic() + wait
    while True:
        cpu = psutil.cpu_percent(interval=3)
        print(json.dumps(dict(preflightCpuPercent=cpu, utc=time.time())), file=log, flush=True)
        if cpu <= limit:
            return True
        if time.monotonic() >= deadline:
            return False
        time.sleep(min(30, max(0, deadline - time.monotonic())))


def decision(results):
    for status in ("failed", "regression", "inconclusive"):
        if status in results:
            return status
    return "pass"


def run(args, log):
    inputs = {"aot": (args.aot_a, args.aot_b), "managed": (args.managed_a, args.managed_b)}
    pins = {name: m.sha(TOOLS / name) for name in ("moduleapps.py", "pressure.py")}
    print(json.dumps(dict(tools=pins, cpuLimit=args.max_cpu, pilot=args.pilot)), file=log, flush=True)
    results = []
    for suite in args.suites:
        for mode, pair in inputs.items():
            a, b = (args.app_a, args.app_b) if mode == "aot" and suite == "app" else pair
            for control in ([True, False] if suite not in ("pressure", "soak") else [False]):
                if any(m.sha(TOOLS / name) != digest for name, digest in pins.items()):
                    raise RuntimeError("Measurement tools changed during the run")
                name = ("m0" if control else "m5") + "-" + mode + "-" + suite
                print("preparing", name, flush=True)
                if not preflight(log, args.max_cpu, args.wait):
                    print("busy", name, flush=True)
                    return "failed"
                target = args.out / name
                cmd = command(suite, mode, a, b, target, control=control, pilot=args.pilot)
                with (args.out / (name + ".log")).open("xb") as output:
                    rc = subprocess.run(cmd, stdout=output, stderr=subprocess.STDOUT).returncode
                summary = target / "summary.json"
                status = json.loads(summary.read_bytes())["decision"] if summary.exists() else "failed"
                if {"pass": 0, "failed": 1, "inconclusive": 2, "regression": 3}.get(status) != rc:
                    status = "failed"
                print(json.dumps(dict(name=name, decision=status, code=rc)), file=log, flush=True)
                print(name, status, flush=True)
                results.append(status)
                if status == "failed" and args.stop_on_error:
                    return status
    return decision([*results, "inconclusive"] if args.pilot else results)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("app_a", "app_b", "aot_a", "aot_b", "managed_a", "managed_b", "out"):
        parser.add_argument(name, type=Path)
    parser.add_argument("--suites", nargs="+", choices=SUITES, default=SUITES)
    parser.add_argument("--pilot", action="store_true", help="Short comparison only. Never qualifies a release.")
    parser.add_argument("--max-cpu", type=float, default=100, help="Preflight ceiling, percentage of machine CPU")
    parser.add_argument("--wait", type=float, default=0, help="Max seconds to wait for each preflight")
    parser.add_argument("--stop-on-error", action="store_true")
    args = parser.parse_args()
    if not 0 < args.max_cpu <= 100 or args.wait < 0 or len(set(args.suites)) != len(args.suites):
        parser.error("Invalid preflight or duplicate suites")
    for folder in (args.app_a, args.app_b, args.aot_a, args.aot_b, args.managed_a, args.managed_b):
        m.require(folder.is_dir() and not args.out.resolve().is_relative_to(folder.resolve()), "invalid_bundle")
    args.out.mkdir(parents=True, exist_ok=False)
    with (args.out / "matrix.jsonl").open("x", encoding="utf-8") as log:
        status = run(args, log)
    print("matrix", status)
    return {"pass": 0, "failed": 1, "inconclusive": 2, "regression": 3}[status]


if __name__ == "__main__":
    raise SystemExit(main())
