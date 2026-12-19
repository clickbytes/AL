"""Replay a recorded R01 publication without starting the runtime or Windows Sandbox."""
from pathlib import Path
import argparse
import re
import json
import subprocess
import sys
import uuid

ROOT = Path(__file__).resolve().parents[2]
EVIDENCE = ROOT / "docs/evidence/IT-0010"
TESTS = ROOT / "tests"
sys.path.insert(0, str(TESTS / "PublishedAot"))
import verify_runtime


def require(condition, label):
    if not condition:
        raise ValueError(label)


def read(path):
    return json.loads(path.read_bytes())


def check_sandbox(report, image, digest):
    require(report["image"] == image and image["kind"] == "fresh-image", "Sandbox image")
    require(report["architecture"] == "AMD64" and report["runtime"]["sharedRuntimeObserved"] is False,
            "Guest runtime")
    require(all(report[key].lower() == digest for key in ("expectedSha256", "actualSha256", "stagedSha256")),
            "Native executable")
    require(report["result"] == "CASES_MATCH" and report["cases"] == [
        dict(input='{"columns":80,"rows":24}', exitCode=0, matched=True,
             stdout='{"cells":1920,"displayed":1920}\r\n', stderr=""),
        dict(input='{"columns":0,"rows":24}', exitCode=2, matched=True,
             stdout="", stderr='{"error":"invalid_grid"}\r\n')], "Guest CLI")
    b = report["broker"]
    require(b["exitCode"] == 0 and b["imageMatched"] is True, "Guest owner")
    a, m = b["status"], b["measure"]
    for field in ("generation", "instance", "requestId"):
        require(uuid.UUID(a[field]).int and uuid.UUID(m[field]).int, field)
    require(a["requestId"] != m["requestId"] and a["ownerPid"] > 0 and
            all(a[k] == m[k] for k in ("instance", "generation", "ownerPid")), "Guest correlation")
    require(a["result"] == dict(protocol=1, capacity=4, reflection=False, modules=[
        dict(id=name, version="1.0.0", state="running") for name in ("al.grid", "al.display")])
        and m["result"] == dict(cells=1920, displayed=1920), "Guest modules")


def check_hashes(manifest, race, idle):
    managed = manifest["managed"]
    require(race == {"aot": manifest["aot"], "managed": managed["AL.Runtime.exe"],
                     **{k: managed[k] for k in ("AL.Runtime.dll", "AL.Contracts.dll", "Abstractions.dll")}},
            "Race publication")
    require(set(idle) == {"managed", "aot"} and idle["managed"]["dll"] == managed["AL.Runtime.dll"]
            and all(idle[k]["exe"] == race[k] for k in idle), "Idle publication")


def verify(folder, tag="b4", *, archived=False):
    run = folder / f"run-{tag}"
    race = folder / "race" / ("b4-linked" if tag == "b4" else tag)
    idle = folder / "idle" / tag
    sandbox = folder / "sandbox" / tag
    if archived:
        require((run / "snapshot.json").is_file(), "Missing archived inputs")
    manifest = read(run / "manifest.json")
    verify_runtime.verify(run)
    if not archived:
        require(verify_runtime.sources() == manifest["inputs"], "STALE runtime sources")
        print("PASS current runtime sources and CLI match archive", flush=True)
    else:
        print("ARCHIVE ONLY: current runtime sources were not compared", flush=True)
    subprocess.run([sys.executable, "-B", TESTS / "Integration/broker_race.py", race], check=True)
    measured = subprocess.check_output([sys.executable, "-B", TESTS / "Integration/broker_idle.py", idle])
    require(json.loads(measured) == read(idle.with_suffix(".log")), "Changed idle report")
    ids = [json.loads(row) for row in (idle/"idle.jsonl").read_bytes().splitlines()]
    headers = {row["mode"]: row for row in ids if "mode" in row}
    race_header = json.loads((race/"race.jsonl").read_bytes().splitlines()[0])
    check_hashes(manifest, race_header, headers)
    require((sandbox/"complete.txt").read_text().strip() == "0", "Guest exit")
    check_sandbox(read(sandbox/"report.json"), read(sandbox/"image.json"), manifest["aot"])
    print("PASS idle replay, publication linkage, guest CLI and broker", manifest["aot"])


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--archive", action="store_true", help="Require a snapshot and skip workspace comparison")
    parser.add_argument("--candidate", help="Replay an IT-0010B candidate, e.g. b6 (default: IT-0010 b4)")
    args = parser.parse_args()
    if args.candidate is None:
        verify(EVIDENCE, archived=args.archive)
    else:
        if not re.fullmatch(r"b[1-9][0-9]*", args.candidate) or int(args.candidate[1:]) < 5:
            parser.error("Expected a candidate from b5 onward")
        verify(EVIDENCE.with_name("IT-0010B"), args.candidate, archived=args.archive)
