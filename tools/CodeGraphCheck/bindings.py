"""CG06: compare only in-corpus call edges, never inferred name matches."""
import json
from pathlib import Path
from cli import ROOT
from contract import complete, group, require


def counts(expected, actual):
    return {"tp": len(expected & actual), "fp": len(actual - expected), "fn": len(expected - actual),
            "extra": sorted(actual - expected), "missing": sorted(expected - actual)}


def check(cli, oracle):
    gold = json.loads((ROOT / oracle["gold"]).read_bytes())
    files = {Path(file).name: file for file in gold["inputs"]}
    expected = set(map(tuple, gold["pairs"]))
    actual, reports = set(), {}
    for key, name in oracle["callers"].items():
        basename, line = key.split(":")
        file = files[basename]
        if (file, name) not in reports:
            response = cli.read("callees", name, "--file", file, "--limit", "100")
            complete(response, name, file)
            reports[file, name] = response
        # CLI groups overloads. Filter on each edge's source ID, not on the union of targets.
        source, nodes, edges = group(reports[file, name], (file, int(line), "method", name), "callees")
        for edge in edges:
            if edge["kind"] == "calls" and edge["source"] == source:
                target, row, kind, label = nodes[edge["target"]]
                if target in files.values() and kind == "method":
                    candidate = f"{Path(target).name}:{row}"
                    require(oracle["callers"].get(candidate) == label, "TARGET_LOCATION_MISMATCH")
                    actual.add((key, candidate))
    by_file = {f: counts({p for p in expected if p[0].startswith(f + ":")},
                         {p for p in actual if p[0].startswith(f + ":")}) for f in files}
    return {"status": "PASS" if actual == expected else "FAIL", "perFile": by_file,
            "methods": len(oracle["callers"]), "pairs": sorted(actual), **counts(expected, actual)}
