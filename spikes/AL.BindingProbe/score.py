"""Score unique declaration pairs after analysis. No inferred edges become ground truth."""
from pathlib import Path
import json
import statistics
import sys


def compare(actual, expected):
    tp = len(actual & expected)
    return {"TP": tp, "FP": len(actual - expected), "FN": len(expected - actual),
            "precision": tp / len(actual) if actual else None,
            "recall": tp / len(expected) if expected else None,
            "extra": sorted(actual - expected), "missing": sorted(expected - actual)}


def score(gold, directory):
    expected = set(map(tuple, gold["pairs"]))
    costs = [json.loads(line) for line in (directory / "costs.jsonl").read_bytes().splitlines()]
    for name in ("roslyn", "extract", "all", "unique"):
        actual = set(map(tuple, json.loads((directory / f"{name}.json").read_bytes())["pairs"]))
        rows = [r for r in costs if r["name"] == name]
        if {r["trial"] for r in rows} != {1, 2, 3}:
            raise ValueError(f"Missing trials for {name}")
        report = {"name": name, "overall": compare(actual, expected)}
        for path in gold["inputs"]:
            key = Path(path).name
            report[key] = compare({p for p in actual if p[0].startswith(key + ":")},
                                  {p for p in expected if p[0].startswith(key + ":")})
        report["median"] = {key: statistics.median(row[key] for row in rows)
                            for key in rows[0] if key not in {"name", "trial", "utc"}}
        yield report


if __name__ == "__main__":
    oracle = json.loads(Path(sys.argv[1]).read_bytes())
    print(json.dumps(list(score(oracle, Path(sys.argv[2]))), indent=2))
