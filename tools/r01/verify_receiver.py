"""Audit fault-injected receiver logs. No live operations."""
import json
from pathlib import Path
import statistics
import sys
import uuid

from verify_recovery import records, require


def check(path, busy="owner_busy"):
    observations = records(path, "RECEIVER",
        "PASS 30 receiver recoveries, 540 complete requests staged, 540 expirations")
    generations, identities, requests = set(), set(), set()
    durations, handles, memory = [], [], []
    for series in range(1,4):
        for cycle in range(1,6):
            for both in (False,True):
                row = next(observations)
                require(int(row["cycle"]) == cycle and int(row["series"]) == series, "Order")
                generation = uuid.UUID(row["generation"])
                if cycle == 1 and not both:
                    require(generation.int and generation not in generations, "Expected fresh generation")
                    generations.add(generation)
                    current = generation
                require(current == generation, "Replacement generation")
                identities.add((int(row["pid"]),int(row["born"])))
                require(int(row["expired"]) == (20 if both else 16) and
                        row["control"] == (busy if both else "ok"), "Budget")
                require(int(row["marker"]) == series*100 + cycle*2 + both, "Incorrect effect")
                for key in ("m","s"):
                    value = uuid.UUID(row[key])
                    require(value.int and value not in requests, "Request ID reuse")
                    requests.add(value)
                duration = int(row["recoveredMs"])
                require(3900 <= int(row["closedMs"]) <= duration <= 6000, "Recovery window")
                durations.append(duration)
                handles.append(int(row["handles"]))
                memory.append(int(row["commit"]))
    require(next(observations,None) is None and len(identities) == 1 and
            min(next(iter(identities))) > 0 and min(handles) > 0 and min(memory) > 0, "Identity or sample")
    return dict(generations=len(generations), recovered=len(durations), controls=len(requests),
                minMs=min(durations), medianMs=statistics.median(durations), maxMs=max(durations),
                handles=[min(handles),max(handles)], commitBytes=[min(memory),max(memory)])


if __name__ == "__main__":
    import argparse
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--b4", action="store_true", help="Expect the archived owner's unavailable classification")
    parser.add_argument("managed", type=Path)
    parser.add_argument("aot", type=Path)
    args = parser.parse_args()
    busy = "owner_unavailable" if args.b4 else "owner_busy"
    print(json.dumps({mode:check(path,busy) for mode,path in
                      (("managed",args.managed),("aot",args.aot))}, indent=2))
