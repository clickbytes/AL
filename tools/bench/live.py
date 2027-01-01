"""Host and client observations for simultaneous CMD workloads. No Desktop process is involved."""
import json
import math
import subprocess
import sys

import measure
from stats import percentiles

CASES = ("idle-1", "idle-8", "idle-16", "idle-32", "output-8", "agents-16", "focus-32")


def summarize(name, output):
    """Check that the complete scheduled workload ran before interpreting any of its timings."""
    result = json.loads(output)
    elapsed = result["elapsedMs"]
    panes = result["panes"]
    count = int(name.split("-")[1])
    if result["name"] != name or len(panes) != count or not math.isfinite(elapsed) or elapsed <= 0:
        raise ValueError("Unexpected workload result.")
    for index, pane in enumerate(panes):
        expected = {"output-8": 30, "agents-16": 12, "focus-32": 30 if index == 0 else 6}.get(name, 0)
        if (len(pane["writeToFrameMs"]) != expected or pane["reads"] < 1 or
                not expected <= pane["frames"] <= pane["reads"] or pane["screenTextBytes"] < 0):
            raise ValueError(f"Incomplete workload for pane {index}.")
    for metric in ("reads", "frames", "screenTextBytes"):
        result[metric] = sum(pane[metric] for pane in panes)
    result["readyMs"] = percentiles(pane["readyMs"] for pane in panes)
    if name == "focus-32":
        result["focusMs"] = percentiles(panes[0]["writeToFrameMs"])
        panes = panes[1:]
    if not name.startswith("idle-"):
        result["workerMs"] = percentiles(ms for pane in panes for ms in pane["writeToFrameMs"])
    before, after = result["before"], result["after"]
    result["runnerAllocatedBytes"] = after["runnerAllocatedBytes"] - before["runnerAllocatedBytes"]
    for group in ("host", "runner", "shells"):
        cpu = after[group]["cpuMs"] - before[group]["cpuMs"]
        if not math.isfinite(cpu) or cpu < 0:
            raise ValueError(f"Invalid CPU time for {group}.")
        result[group + "CpuMs"] = cpu
    return result


def measure_cases(cases, context, programs, variables):
    for name in cases:
        print(f"Measuring {name}", flush=True)
        log = context.folder / f"{name}.log"
        try:
            output = measure.invoke(programs, lambda pid: ["--live", name, str(pid)], variables, log, timeout=210)
            yield summarize(name, output)
        except (RuntimeError, ValueError, KeyError, TypeError, subprocess.SubprocessError) as error:
            print(f"{name}: {error}", file=sys.stderr)
            yield {"name": name, "failed": f"invalid or incomplete measurement, see {log.name}"}


def markdown(rows):
    table = ["| Workload | Elapsed ms | Host CPU ms | Runner CPU ms | Shell CPU ms | Frames | "
             "Write to frame ms, p50 / p95 / p99 |",
             "| --- | ---: | ---: | ---: | ---: | ---: | ---: |"]
    for row in rows:
        if "failed" in row:
            table.append(f"| {row['name']} | {row['failed']} | | | | | |")
            continue
        timing = row.get("focusMs", row.get("workerMs"))
        cell = "idle" if timing is None else " / ".join(f"{timing[key]:.2f}" for key in ("p50", "p95", "p99"))
        table.append(f"| {row['name']} | {row['elapsedMs']:.0f} | {row['hostCpuMs']:.1f} | "
                     f"{row['runnerCpuMs']:.1f} | {row['shellsCpuMs']:.1f} | {row['frames']} | {cell} |")
    return "\n".join(table) + "\n\nThe focus row measures the first shell only. The runner draws no UI.\n"
