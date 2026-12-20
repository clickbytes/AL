"""Repeat the existing two-session listing probe on a verified Windows lab."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import platform
import statistics
import subprocess
import sys

from regression import verify_bundle


OPERATIONS = ("pwsh_ls_first_frame", "pwsh_ls_completed_frame", "sibling_echo_under_listing",
              "listing_history_page")


def measure(stage, out):
    if out.is_relative_to(stage):
        raise ValueError("Keep evidence outside the immutable stage")
    for bundle in ("app", "lab"):
        verify_bundle(stage, bundle)
    out.mkdir(parents=True, exist_ok=False)
    metadata = dict(platform=platform.platform(), cpu=platform.processor(), logicalCpus=os.cpu_count(),
                    shell=subprocess.check_output(["pwsh", "-NoProfile", "-Command",
                        "$PSVersionTable.PSVersion.ToString()"], text=True).strip(),
                    inventorySha256={name: hashlib.sha256((stage / name).read_bytes()).hexdigest()
                                     for name in ("app.json", "lab.json", "inputs.json")})
    (out / "environment.json").write_text(json.dumps(metadata, indent=2))
    samples = {op: [] for op in OPERATIONS}
    for index in range(1, 6):
        log = out / f"listing-{index}.log"
        with log.open("wb") as stream:
            subprocess.run([sys.executable, "-B", str(Path(__file__).with_name("probe.py")),
                            stage / "lab", "listing"], stdout=stream, stderr=subprocess.STDOUT, check=True)
        rows = [json.loads(line) for line in log.read_text(encoding="utf-8").splitlines() if line.startswith("{")]
        for operation in OPERATIONS:
            values = [row["ms"] for row in rows if row.get("operation") == operation]
            if len(values) != 1 or values[0] < 0:
                raise ValueError(f"{log}: missing or invalid {operation}")
            samples[operation].append(values[0])
    summary = {op: dict(n=len(values), medianMs=statistics.median(values), maxMs=max(values))
               for op, values in samples.items()}
    (out / "summary.json").write_text(json.dumps(summary, indent=2))
    print(json.dumps(summary))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("stage", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    measure(args.stage.resolve(strict=True), args.output.resolve())
