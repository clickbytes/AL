"""Run from the AL checkout. Exit 0 for a match, 3 for missing index, 1 for other failures."""
import argparse
import json
import os
from pathlib import Path
import subprocess

import bindings
import suggestion
from cli import Cli, EVIDENCE, ROOT, Unavailable, has_index, verify_inputs
from contract import require, timestamp


ERRORS = (Unavailable, OSError, subprocess.TimeoutExpired, KeyError, TypeError, ValueError, StopIteration)


def run(cli):
    if not has_index(ROOT):
        return {"status": "NO_INDEX", "CG05": "NOT RUN", "CG06": "NOT RUN"}
    cli.preflight()
    stamp = timestamp(cli.read("status"))
    verify_inputs()
    oracle = json.loads((EVIDENCE / "oracle.json").read_bytes())
    result = {"lastIndexed": stamp, "status": "PASS"}
    for stage, module in [("CG05", suggestion), ("CG06", bindings)]:
        try:
            result[stage] = (module.check(cli, oracle, stamp) if stage == "CG05"
                             else module.check(cli, oracle))
        except ERRORS as error:
            result[stage] = {"status": "PARTIAL", "reason": str(error)}
        if result[stage]["status"] != "PASS":
            result["status"] = "NOT_CONFIRMED"
    require(timestamp(cli.read("status")) == stamp, "INDEX_CHANGED")
    verify_inputs()
    return result


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--bundle", type=Path, default=Path(os.environ.get("APPDATA", ".")) /
                        "npm/node_modules/@colbymchenry/codegraph/node_modules/@colbymchenry/codegraph-win32-x64")
    parser.add_argument("--softwaregraph", type=Path, required=True, help="Trusted local SoftwareGraph.dll")
    args = parser.parse_args()
    cli = Cli(args.bundle.resolve(), args.softwaregraph.resolve())
    try:
        result = run(cli)
    except ERRORS as error:
        result = {"status": "NOT_CONFIRMED", "reason": str(error)}
    print(json.dumps({**result, "trace": cli.calls}, indent=2))
    return {"PASS": 0, "NO_INDEX": 3}.get(result["status"], 1)


if __name__ == "__main__":
    raise SystemExit(main())
