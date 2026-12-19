"""Link every live identity back to the exact earlier report without opening processes."""
from collections import defaultdict
import hashlib
import json
from pathlib import Path
import sys
import history


def verify(series):
    root = history.ROOT
    saved = history.build()
    frozen = history.MANIFEST.with_name("history.json")
    if saved != json.loads(frozen.read_bytes()):
        raise ValueError("Frozen history differs from verified sources")
    index = defaultdict(dict)
    for row in saved["entries"]:
        index[row["pid"]][int(row["createdFileTime"])] = row["source"]
    observed, hits = set(), []
    for group in sorted(series.iterdir()):
        if not group.is_dir():
            continue
        manifest = json.loads((group / "inputs.json").read_bytes())["inputs"]
        for path in [frozen, *(root/"spikes/AL.PidHistory").glob("*.cs"),
                     root/"spikes/AL.PtyProbe/ProcessLease.cs",
                     root/"spikes/AL.LiveIpcProbe/TerminalSession.cs"]:
            if hashlib.sha256(path.read_bytes()).hexdigest() != manifest[path.relative_to(root).as_posix()]:
                raise ValueError(f"Changed input {path.name}")
        paths = sorted(group.glob("??-*.json"))
        if len(paths) != 9:
            raise ValueError("Missing or extra observations")
        for path in paths:
            record = json.loads(path.read_bytes())
            proc = record["Owner"]["Start"]["Process"]
            pid, now = proc["Pid"], int(proc["CreatedFileTime"])
            if (pid, now) in observed or proc["AcceptedCurrent"] is not True:
                raise ValueError(f"Live process mismatch in {path}")
            observed.add((pid, now))
            prior = max((x for x in index[pid] if x < now), default=None)
            if (proc["PriorCreated"] != (str(prior) if prior else None)
                    or proc["Reused"] is not bool(prior)
                    or proc["RejectedPrior"] is not bool(prior)):
                raise ValueError(f"Stale process mismatch in {path}")
            if prior:
                hits.append(dict(pid=pid, previous=str(prior), current=str(now),
                                 source=index[pid][prior], live=path.relative_to(root).as_posix()))
    if len(observed) != 54:
        raise ValueError("Incomplete paired series")
    return dict(observed=len(observed), recycled=len(hits), evidence=hits)


if __name__ == "__main__":
    print(json.dumps(verify(Path(sys.argv[1]).resolve()), indent=2))
