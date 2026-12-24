"""Keep the result of each local CI run by source tree, and find one that satisfies a new request."""
import argparse
import datetime
import json
from pathlib import Path
import sys

import deliver

MODES = ("fast", "full")  # Weakest first: a later mode satisfies an earlier one.


def path(root, tree, mode):
    return Path(root) / "results" / f"{tree}-{mode}.json"


def read(file):
    try:
        return json.loads(Path(file).read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return None


def record(root, run_result, now=None):
    finished = (now or datetime.datetime.now(datetime.timezone.utc)).isoformat()
    target = path(root, run_result["tree"], run_result["mode"])
    target.parent.mkdir(parents=True, exist_ok=True)
    temporary = target.with_suffix(".tmp")
    temporary.write_text(json.dumps(dict(run_result, finished=finished), indent=2) + "\n", encoding="utf-8")
    temporary.replace(target)
    return target


def candidates(root, tree, mode):
    """The recorded results that are at least as strong as `mode`, weakest first."""
    found = (read(path(root, tree, each)) for each in MODES[MODES.index(mode):])
    return [result for result in found if result]


def lookup(root, tree, mode, sdk, delivered=False):
    for result in candidates(root, tree, mode):
        if not result["passed"] or result["sdk"] != sdk:
            continue
        # A delivery counts only while its files are still kept.
        if delivered and not (result["delivered"] and deliver.read(root, result["commit"])):
            continue
        return result
    return None


def line(result):
    return f"CI PASSED earlier for the same tree (commit {result['commit'][:8]}, {result['mode']})"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=("record", "lookup"))
    parser.add_argument("--root", type=Path, required=True)
    parser.add_argument("--tree")
    parser.add_argument("--mode", choices=MODES)
    parser.add_argument("--sdk")
    parser.add_argument("--delivered", action="store_true")
    options = parser.parse_args()
    if options.action == "record":
        record(options.root, json.load(sys.stdin))
        return 0
    found = lookup(options.root, options.tree, options.mode, options.sdk, options.delivered)
    if found:
        print(line(found))
    return 0 if found else 1


if __name__ == "__main__":
    sys.exit(main())
