"""Replay all 20 points and apply warm-plan.md. Time values are milliseconds."""
import json
from pathlib import Path
from statistics import median
import sys
import warm
import verify


def summarize(folder):
    groups = {}
    for name, mode, variant in warm.order():
        d = json.loads((folder / name).read_bytes())
        r = verify.point(d, mode, 32, 5, 30)
        s = d["Sample"]
        prof = s["Profile"]
        if len(prof["Timings"]) != 32:
            raise ValueError(name)
        overhead = d["SetupMs"] + s["StartMs"] + s["StopMs"] + d["FinishMs"]
        # DataMs is measured from before begin and already includes StartMs.
        elapsed = overhead - s["StartMs"] + s["DataMs"]
        groups.setdefault((mode, variant), []).append(dict(
            valid=r["passed"] and r["fast"], p95=r["p95"], cpu=r["cpu"], overhead=overhead,
            elapsed=elapsed, stop=s["StopMs"], wait=prof["Wait"],
            close=max(t[2]-t[1] for t in prof["Timings"])))
    result = {}
    for mode in ("local", "pipe"):
        record = result[mode] = {}
        for variant in ("cold", "warm"):
            rows = groups[mode, variant]
            summary = {k: median(r[k] for r in rows) for k in rows[0] if k != "valid"}
            record[variant] = dict(medians=summary, correct=sum(r["valid"] for r in rows),
                worstP95=max(r["p95"] for r in rows), slow=sum(r["stop"] >= 75 for r in rows))
        a, b = record["cold"], record["warm"]
        record["adopt"] = (a["correct"] == b["correct"] == 5 and not b["slow"]
            and a["medians"]["stop"] - b["medians"]["stop"] >= 25
            and a["medians"]["overhead"] - b["medians"]["overhead"] >= 15)
    return result


if __name__ == "__main__":
    print(json.dumps(summarize(Path(sys.argv[1])), indent=2))
