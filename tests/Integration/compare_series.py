"""Replay and compare two matched pairs. No processes started."""
from collections import defaultdict
import json
import math
from pathlib import Path
import statistics
import sys

from broker_series import replay, decode, require, sha


def metrics(values):
    require(bool(values) and min(values) > 0, "Invalid times")
    return dict(n=len(values), medianMs=statistics.median(values),
                p95Ms=sorted(values)[math.ceil(.95 * len(values)) - 1], maxMs=max(values))


def compare(root, labels):
    owners, commands, inputs, builds = set(), set(), {}, {}
    samples, per_mode, grouped = defaultdict(list), defaultdict(list), defaultdict(list)
    for index, label in enumerate(labels):
        folder = root / label
        check = replay(folder)
        path = folder / "series.jsonl"
        inputs[label] = sha(path)
        # Group A,B,B,A by the position assigned before capture.
        build = "A" if index in (0, 3) else "B"
        for row in map(decode, path.read_bytes().splitlines()[1:]):
            event = row["event"]
            if event == "start":
                key = build + "/" + row["mode"]
                fingerprint = dict(exe=row["exe"], libraries=row["libraries"])
                require(builds.setdefault(key, fingerprint) == fingerprint, "Binary mismatch")
                values, points = [], []
            elif event == "exit":
                require(len(values) == 55 and len(points) == 5, "Session size")
                samples[key].append(dict(label=label, generation=generation, **metrics(values),
                    deltaHandles=points[-1]["handles"] - points[0]["handles"],
                    deltaCommitBytes=points[-1]["commit"] - points[0]["commit"]))
                grouped[key].extend(values)
                per_mode[label, key.split("/")[1]].extend(values)
            else:
                for call in row["calls"] if event == "pair" else [row["call"]]:
                    uid = call["reply"]["requestId"]
                    require(uid not in commands, "Repeated command across sets")
                    commands.add(uid)
                    if event == "ready":
                        generation = call["reply"]["generation"]
                        require(generation not in owners, "Duplicate owner generation")
                        owners.add(generation)
                    else:
                        values.append((call["end"] - call["start"]) / 1e6)
                if event == "control":
                    points.append(row["sample"])
        for mode, totals in check.items():
            for field, value in metrics(per_mode[label, mode]).items():
                require(totals[field] == value, "Independent aggregation mismatch")
    require(len(owners) == 24 and len(commands) == 1344, "Total count")
    pairs, resource_flags = {}, {}
    for mode in ("managed", "aot"):
        require(builds["A/" + mode] != builds["B/" + mode], "Indistinguishable binaries")
        results = []
        for a, b in ((0, 1), (3, 2)):
            base = metrics(per_mode[labels[a], mode])
            test = metrics(per_mode[labels[b], mode])
            delta = test["p95Ms"] - base["p95Ms"]
            results.append(dict(A=labels[a], B=labels[b], base=base, test=test,
                deltaMs=delta, regression=delta > 10 and delta > base["p95Ms"] * .20))
        pairs[mode] = dict(pairs=results, investigate=all(r["regression"] for r in results))
    for key, records in samples.items():
        require(len(records) == 6, "Missing session")
        resource_flags[key] = dict(handles=all(r["deltaHandles"] > 16 for r in records),
                                  commit=all(r["deltaCommitBytes"] > 8 * 2**20 for r in records))
    return dict(replies=len(commands), sessions=len(owners), inputs=inputs, builds=builds,
                aggregate={k:metrics(v) for k,v in grouped.items()},
                comparisons=pairs, resources=resource_flags, perSession=samples)


if __name__ == "__main__":
    if len(sys.argv) != 6 or len(set(sys.argv[2:])) != 4:
        raise SystemExit("compare_series.py ROOT A1 B1 B2 A2")
    print(json.dumps(compare(Path(sys.argv[1]), sys.argv[2:]), indent=2))
