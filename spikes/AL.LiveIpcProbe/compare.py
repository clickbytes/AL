"""Paired signals vs polling, fixed protocol. Data are kept if any series fails."""
import argparse
import json
from pathlib import Path
from statistics import median

import run
import verify

ORDER = "poll signal signal poll poll signal".split()


def measure(target, name, exe):
    if exe:
        run.main(exe.resolve(strict=True), target)
    observations = verify.verify(target)
    for i, row in enumerate(observations, 1):
        record = json.loads((target/f"{i:02}-{row['mode']}.json").read_bytes())
        verify.require(record["CaptureMode"] == name, "wrong variant")
        row.update(capture=name, ownerCpu=record["OwnerCpuMs"], finalize=record["FinalizeMs"])
    return observations


def compare(rows):
    results = []
    for mode in ("flow", "resume", "abort"):
        metrics = {}
        for variant in ("poll", "signal"):
            group = [r for r in rows if r["mode"] == mode and r["capture"] == variant]
            verify.require(len(group) == 9, "incomplete comparison")
            metrics[variant] = {k:median(r[k] for r in group) for k in ("p95", "ownerCpu", "stop", "finalize")}
        a, b = metrics["poll"], metrics["signal"]
        results.append(dict(mode=mode, **metrics, saved=a["p95"] - b["p95"],
                            latency=a["p95"] - b["p95"] >= 5,
                            cpu=b["ownerCpu"] <= a["ownerCpu"] * 1.3 + 15.625))
    return dict(results=results, reused=[r for r in rows if r["pidReused"]])


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("target", type=Path)
    parser.add_argument("--poll", type=Path)
    parser.add_argument("--signal", type=Path)
    args = parser.parse_args()
    if bool(args.poll) != bool(args.signal):
        parser.error("Provide both variants or neither")
    if args.poll:
        args.target.mkdir()
    observations = []
    for i, name in enumerate(ORDER, 1):
        observations.extend(measure(args.target/f"{i:02}-{name}", name, getattr(args, name)))
    print(json.dumps(compare(observations), indent=2))
