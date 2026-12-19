"""Run four isolated diagnostic stages, without providing the oracle to any stage."""
from datetime import datetime, timezone
import hashlib
import json
from pathlib import Path
import subprocess
import sys
import time


ROOT = Path("spikes/AL.BindingProbe")
EVIDENCE = Path("docs/evidence/IT-0007/cg")
SOURCES = ["docs/evidence/IT-0007/cg/Fixture.cs", "spikes/AL.IpcProbe/DataSource.cs"]


def verify_inputs():
    for item in json.loads((EVIDENCE / "frozen.json").read_bytes()):
        if hashlib.sha256(Path(item["path"]).read_bytes()).hexdigest().upper() != item["sha256"]:
            raise ValueError(f"Stale input {item['path']}")


def stage(name, argv, output, trial):
    start = time.perf_counter_ns()
    result = subprocess.run(["rtk", "proxy", *argv], capture_output=True, timeout=30)
    elapsed = (time.perf_counter_ns() - start) / 1e6
    if result.returncode:
        raise RuntimeError(f"{name} exited {result.returncode}: {result.stderr.decode()}")
    document = json.loads(result.stdout)
    counters = json.loads(result.stderr)
    path = output / f"{name}.json"
    if trial == 1:
        path.write_bytes(result.stdout)
    elif result.stdout != path.read_bytes():
        raise ValueError(f"Non-reproducible result {name} in trial {trial}")
    return {"trial": trial, "name": name, "wallMs": elapsed, **counters,
            "stdoutBytes": len(result.stdout),
            "pairsBytes": len(json.dumps(document["pairs"], separators=(",", ":")).encode())}


def run(bundle, roslyn, refs, output):
    verify_inputs()
    output.mkdir()
    node = bundle / "node.exe"
    stages = {
        "roslyn": [roslyn, refs, *SOURCES],
        "extract": [node, ROOT / "extract.cjs", bundle, *SOURCES],
        "all": [node, ROOT / "infer.cjs", "all", output / "extract.json"],
        "unique": [node, ROOT / "infer.cjs", "unique", output / "extract.json"],
    }
    with (output / "costs.jsonl").open("x", encoding="utf-8") as log:
        for trial in range(1, 4):
            for name, argv in stages.items():
                timestamp = datetime.now(timezone.utc).isoformat()
                record = stage(name, argv, output, trial)
                print(json.dumps({"utc": timestamp, **record}), file=log, flush=True)
    verify_inputs()


if __name__ == "__main__":
    run(*(Path(value) for value in sys.argv[1:]))
