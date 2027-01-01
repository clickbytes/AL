"""Replay a live Desktop session across equal load and idle cycles on a disposable Windows account."""

import argparse
import json
import os
from pathlib import Path
import subprocess
import tempfile
import time

import publish
import soak_stage
import soak_trace


# Cycles, seconds per cycle excluding startup and shutdown, total PTYs.
WORKLOAD = {"smoke": (2, 10, 2), "pilot": (12, 300, 8), "day": (96, 300, 16)}


def checkpoint(result, summary):
    temporary = result.with_suffix(".tmp")
    temporary.write_text(json.dumps(summary, indent=2) + "\n", encoding="utf-8")
    temporary.replace(result)


def require_pilot(path, inputs):
    record = json.loads(path.read_bytes())
    if (record.get("mode") != "pilot" or record.get("status") != "completed" or
            len(record.get("cycles", [])) != WORKLOAD["pilot"][0] or record.get("inputs") != inputs or
            record.get("errors") != 0 or record.get("missed_steps") != 0 or record.get("survivors") != []):
        raise ValueError("An eight-hour run requires a complete one-hour pilot for these inputs")


def launch(target, env, report, step, seconds, terminals):
    result = subprocess.run([target / "AL.Desktop.exe", "--soak", report, step, str(seconds), str(terminals)],
                            cwd=target, env=env, timeout=seconds + 120)
    if result.returncode:
        raise RuntimeError(f"Desktop {step} exited with code {result.returncode} (see {report.name})")
    return report.read_text(encoding="utf-8").splitlines()


def exercise(stage, target, mode, pilot=None, shell="cmd"):
    count, seconds, terminals = WORKLOAD[mode]
    inputs = {name: publish.digest(stage / name) for name in ("soak-inputs.json", "published-lab.json")}
    inputs["foreground_shell"] = shell
    for script in (__file__, soak_stage.__file__, soak_trace.__file__):
        inputs[Path(script).name] = publish.digest(Path(script))
    if mode == "day":
        require_pilot(pilot, inputs)
    env = soak_stage.recovery.isolated_environment(stage / "result.json")
    env["AL_SOAK_SHELL"] = shell
    cycles = []
    summary = {"mode": mode, "inputs": inputs, "terminals": terminals, "seconds_per_cycle": seconds,
               "samples_every_seconds": 5, "echo_period_seconds": 1, "cycles": cycles,
               "status": "incomplete", "errors": 0}
    summary["images"] = {name: publish.digest(target / name) for name in
                         ("AL.Desktop.exe", "AL.SessionHost.exe", "TerminalFixture.exe")}
    started = time.monotonic()
    result = stage / "result.json"

    def cleanup():
        if launch(target, env, stage / "cleanup.txt", "cleanup", seconds, terminals) != ["PASS"]:
            raise ValueError("Could not verify the isolated host's exit")

    try:
        with soak_stage.recovery.cleanup_after(cleanup):
            for index in range(count):
                summary["attempt"] = index + 1
                report = stage / f"cycle-{index + 1:03}.txt"
                lines = launch(target, env, report, "start" if not index else "resume", seconds, terminals)
                item = soak_trace.cycle(lines, seconds, terminals, cycles[-1] if cycles else None)
                cycles.append(item)
                checkpoint(result, summary)
                print(f"cycle {index + 1}/{count}, {item['draws']} draws, p95 {item['draw_p95_ms']} ms", flush=True)
        observed = {tuple(process) for cycle in cycles for process in cycle["processes"]}
        summary["survivors"] = [pair for pair in sorted(observed) if soak_trace.same_process(*pair)]
        if summary["survivors"]:
            raise RuntimeError("Observed processes remained alive after cleanup")
        summary["trends"] = soak_trace.trends(cycles)
        summary["missed_steps"] = sum(item["missed_steps"] for item in cycles)
        if summary["missed_steps"]:
            raise RuntimeError("The fixed-rate load was interrupted")
        summary["status"] = "completed"
    except BaseException as error:
        summary.update(errors=1, failure_type=type(error).__name__)
        raise
    finally:
        summary["elapsed_seconds"] = round(time.monotonic() - started, 3)
        checkpoint(result, summary)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("lab", type=Path, help="published --tests lab with adjacent lab.json")
    parser.add_argument("--output", type=Path, required=True, help="existing private build directory")
    parser.add_argument("--mode", choices=WORKLOAD, default="smoke")
    parser.add_argument("--shell", choices=("cmd", "powershell"), default="cmd", help="foreground shell")
    parser.add_argument("--pilot-report", type=Path, help="pilot result.json, required for day")
    args = parser.parse_args()
    if args.mode == "day" and args.pilot_report is None:
        parser.error("--mode day requires --pilot-report")
    if os.name != "nt":
        parser.error("Windows x64 required")
    output = args.output.resolve(strict=True)
    if output.is_relative_to(publish.ROOT):
        parser.error("Use a private build directory outside the checkout")
    stage = Path(tempfile.mkdtemp(prefix="AL-soak-", dir=output))
    print("stage", stage, flush=True)
    target = soak_stage.build(stage, args.lab)
    exercise(stage, target, args.mode, args.pilot_report, args.shell)
    soak_stage.discard(stage)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
