"""Post-hoc cross-check of invocation names, separate from target binding."""
from collections import Counter
import json
from pathlib import Path
import re
import sys


def names(directory):
    source = json.loads((directory / "extract.json").read_bytes())
    semantic = json.loads((directory / "roslyn.json").read_bytes())
    methods = {n["id"]: n["key"] for n in source["nodes"]}
    extracted = Counter(
        (methods[c["fromNodeId"]], c["line"], c["referenceName"].split(".")[-1])
        for c in source["calls"] if c["fromNodeId"] in methods
    )
    # This fixture has no generic method with qualified type names.
    resolved = Counter(
        (c["caller"], c["line"], re.sub(r"<.*>$", "", c["method"].split("(")[0].split(".")[-1]))
        for c in semantic["calls"]
    )
    return {"rawNames": len(source["calls"]), "inScope": sum(extracted.values()),
            "semanticNames": sum(resolved.values()), "matched": sum((resolved & extracted).values()),
            "missing": list((resolved - extracted).elements()),
            "extra": list((extracted - resolved).elements())}


def check_correction(directory):
    original = json.loads((directory / "gold.json").read_bytes())
    corrected = json.loads((directory / "gold-erratum.json").read_bytes())
    original["pairs"].remove(["Fixture.cs:27", "Fixture.cs:16"])
    corrected["pairs"].remove(["Fixture.cs:27", "Fixture.cs:17"])
    if original != corrected:
        raise ValueError("Unexpected change to oracle")


if __name__ == "__main__":
    directory = Path(sys.argv[1])
    check_correction(directory.parent)
    print(json.dumps(names(directory), indent=2))
