"""Audit successful IPC series and optionally reconstruct the first probe's sources."""
import argparse
import hashlib
import json
from pathlib import Path
import math
import compare
import verify

ROOT = Path(__file__).resolve().parents[2]
BASE = ROOT / "docs/evidence/IT-0008B/ipc"
require = verify.require


def check_inputs(path, old=None):
    data = json.loads((path / "inputs.json").read_bytes())
    for name, digest in data["inputs"].items():
        source = (ROOT / name).resolve(strict=True)
        require(source.is_relative_to(ROOT), "source outside AL")
        raw = source.read_bytes()
        if old is not None and source.parent == Path(__file__).parent.resolve() and source.name in old:
            raw = old[source.name].encode("utf-8")
        require(hashlib.sha256(raw).hexdigest()==digest, name)
    return data


def baseline(destination):
    live = BASE/"live-01"
    old = json.loads((live/"sources.json").read_bytes())
    data = check_inputs(live, old)
    if destination:
        destination.mkdir()
        for relative in data["inputs"]:
            p = (ROOT / relative).resolve(strict=True)
            out = destination / p.relative_to(ROOT)
            out.parent.mkdir(parents=True, exist_ok=True)
            blob = old[p.name].encode("utf-8") if p.parent == Path(__file__).parent.resolve() and p.name in old else p.read_bytes()
            out.write_bytes(blob)
    rows = verify.verify(live)
    print("live-01", len(rows), "observations")


def contrast(folder, packed, poll=None):
    observed, builds = [], {}
    for i, variant in enumerate(compare.ORDER, 1):
        path = folder / f"{i:02}-{variant}"
        inputs = check_inputs(path)
        key = inputs["dll"]
        require(key == builds.setdefault(variant, key), "binary changed")
        extras = [s for s in inputs["inputs"] if "AL.PackedIpcProbe/" in s]
        require(bool(extras) == (packed and variant=="signal"), "variant sources")
        require(len(list(path.glob("??-*.json")))==9 and not list(path.glob("*.log")), "unexpected entries")
        for raw in path.glob("??-*.json"):
            d = json.loads(raw.read_bytes())
            require(all(math.isfinite(d[k]) and d[k]>=0 for k in ("OwnerCpuMs", "FinalizeMs")), "invalid timing")
            for step in d["Client"]["Trace"]:
                if step["Phase"] != "end":
                    require(step["Response"]["Stop"] is None, "early cleanup")
                if step["Request"]["Op"] != "resize":
                    require(step["Response"]["Seen"] == 0, "orphan acknowledgement")
        observed.extend(compare.measure(path, variant, None))
    require(builds["poll"] != builds["signal"] and (poll is None or poll == builds["poll"]), "control binary")
    result = compare.compare(observed)
    log = folder.with_suffix(".log").read_text()
    stored = json.loads(log[log.index('{\n  "results"'):])
    require(result == stored, "summary does not match raw records")
    print(folder.name, len(observed), "observations", [(r["mode"], r["latency"], r["cpu"]) for r in result["results"]])
    return builds["poll"]


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--restore-live", type=Path)
    args = parser.parse_args()
    baseline(args.restore_live)
    control = contrast(BASE/"pair-03", False)
    contrast(BASE/"packed-01", True, control)
