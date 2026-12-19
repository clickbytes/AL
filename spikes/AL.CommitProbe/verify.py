"""Reproduce the two retry sizes. A successful diagnostic does not close GOV-03."""
import argparse
import base64
import hashlib
import json
from pathlib import Path
import re
import shutil
import subprocess

MIB = 1024**2
SIZES = [2, 8, 8, 2, 2, 8]


def check(data, mib):
    if (data["mode"] != "memory-detail" or data["activeAfter"] != 0
            or (data["rootExitCode"], data["childExitCode"]) != (79, 79)
            or not data["sameProcesses"] or not data["childMember"] or not data["rootMemberBeforeResume"]
            or data["activeWithChild"] != 2):
        raise RuntimeError("Identity or cleanup unconfirmed")
    settings = data["afterWork"]
    if settings["cpuRate"] != 500 or settings["commitBytes"] != 384 * MIB or not settings["killOnClose"]:
        raise RuntimeError("Unexpected job settings")
    m = data["memory"]
    if not (0 < m["successfulChunks"] <= 50 and m["firstError"] == 1455 and
            m["requestedBytes"] + mib * MIB <= 416 * MIB and m["peakJobMemoryUsed"] > 384 * MIB
            and data["status"] == "FAIL" and
            data["failure"] == "Memory refusal or peak does not establish a job boundary"):
        raise RuntimeError("Original refusal or peak discrepancy not reproduced")
    last = data["diagnostic"]["points"][-1]
    previous = data["diagnostic"]["points"][-2]
    if not (previous["peakJobMemoryUsed"] <= 384*MIB
            < last["peakJobMemoryUsed"] <= m["peakJobMemoryUsed"]):
        raise RuntimeError("Peak did not cross the cap at the first refusal")
    if last["error"] != 1455 or last["attempt"] != m["successfulChunks"] + 1:
        raise RuntimeError("Missing refusal observation")
    stream = base64.b64decode(data["stream"], validate=True)
    (match,) = re.finditer(rb"AL-RETRY:(\d+):([01]):(\d+):(\d+):(\d+):(\d+):END", stream)
    if not stream.index(b"AL-STEP:1455:") < match.start() < stream.index(b"AL-MEM:"):
        raise RuntimeError("Retry out of order")
    size, ok, error, before, during, after = map(int, match.groups())
    if abs(last["childPrivateUsage"] - before) >= MIB // 2:
        raise RuntimeError("Cannot establish that earlier allocations were still held")
    if size != mib:
        raise RuntimeError("Wrong size")
    return dict(mib=mib, chunks=m["successfulChunks"], error=error, allocated=bool(ok),
                rise=during-before, drop=during-after,
                gap=384*MIB-last["childPrivateUsage"]-last["rootPrivateUsage"])


def predicted(row):
    if row["mib"] == 2:
        return (row["allocated"] and row["error"] == 0
                and all(1.5*MIB <= row[k] <= 2.5*MIB for k in ("rise", "drop")))
    return (not row["allocated"] and row["error"] == 1455
            and all(abs(row[k]) < 0.5*MIB for k in ("rise", "drop")))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--run", type=Path, help="published AL.CommitProbe.exe, only for a new series")
    args = parser.parse_args()
    rows = []
    if args.run:
        shell = shutil.which("pwsh.exe")
        if not shell:
            raise RuntimeError("PowerShell 7 required")
        dll = hashlib.sha256(args.run.with_suffix(".dll").read_bytes()).hexdigest()
        args.directory.mkdir(exist_ok=False)
    for i, size in enumerate(SIZES, 1):
        path = args.directory / f"{i:02}-{size}.json"
        if args.run:
            result = subprocess.run([args.run, str(size), shell], timeout=55, capture_output=True)
            path.write_bytes(result.stdout)
            if result.returncode != 1 or result.stderr:
                raise RuntimeError(f"Unexpected result {result.returncode} {result.stderr!r}")
        data = json.loads(path.read_bytes())
        if args.run and data["probeSha256"].lower() != dll:
            raise RuntimeError("Wrong binary")
        rows.append(check(data, size))
        print(rows[-1], flush=True)
    comparable = len({r["chunks"] for r in rows}) == 1 and all(2*MIB < r["gap"] < 8*MIB for r in rows)
    print("GOV-03 FAIL. Comparable:", comparable, "Predicted:", all(map(predicted, rows)))
    return 0 if comparable and all(map(predicted, rows)) else 3


if __name__ == "__main__":
    raise SystemExit(main())
