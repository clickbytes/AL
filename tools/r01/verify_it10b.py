"""Replay b9 from AL root. No client, host, or Sandbox is started."""
import argparse
from pathlib import Path
import sys

import audit
from audit import require, read
import verify_policy
import verify_receiver
import verify_recovery

sys.path.insert(0, str(audit.TESTS / "Integration"))
from broker_race import decode
import broker_continuity
import broker_series
import compare_series
import diagnose_ipc


EVIDENCE = audit.EVIDENCE.with_name("IT-0010B")


def verify_build(manifest, files):
    for name, value in manifest["managed"].items():
        if Path(name).suffix in (".dll",".exe"):
            require(files[f"managed/publish/AL.Runtime/release_win-x64/{name}"] == value, name)
    require(files["native/publish/AL.Runtime/release_win-x64/AL.Runtime.exe"] == manifest["aot"],
            "Native publication")


def verify_tests(folder, log):
    repeated = ("PASS child client reconnect, 4 denials, display=2,4,7,8, exit and removal",
                "Partial peers=16 status=ok",
                "Saturation outstanding=8 refused=8 status=ok completed=8",
                "PASS named pipe reconnect, revocation and regrant, 6 denied, effects=1,4",
                "PASS delayed framed measurement, correlated refusals, empty failed exchanges and recovery",
                "PASS uncooperative handler holds admission after timeout, live status, disconnect and drain")
    require("PASS composition" in log and log.count("6 refusals and successful reuse") == 2,
            "Composition and peer checks")
    for mode in ("managed","aot"):
        suite = (folder/"build"/f"b9-{mode}-suite.log").read_text().strip()
        require(suite in log and all(suite.count(row) == 1 for row in repeated), "Test suite")
        prefix = "Recovery initial=owner_busy closed=20 ms="
        values = [int(s[len(prefix):].split()[0]) for s in suite.splitlines()
                  if s.startswith(prefix) and s.endswith(" sameGeneration=true")]
        require(len(values) == 1 and 3900 <= values[0] <= 6000, "Owner recovery")
        for stem in ("flow-", "flow-transport-", "buffered-recovery-", "receiver"):
            name = f"b9-receiver-{mode}" if stem == "receiver" else f"{stem}{mode}-b9"
            require((folder/"transport"/f"{name}.log").read_text().strip() in log, "Detached test log")


def verify(archived):
    folder = EVIDENCE
    audit.verify(folder, "b9", archived=archived)
    manifest = read(folder/"run-b9/manifest.json")
    verify_build(manifest, read(folder/"build/b9-artifacts.json"))
    log = (folder/"rebuild-b9-01.log").read_text(encoding="utf-8")
    verify_tests(folder, log)
    data = (folder/"policy/b9.jsonl").read_text()
    require(data.strip() in log, "Detached supervisor log")
    checks = verify_policy.check(map(decode,data.splitlines()), manifest)
    require(checks == read(folder/"policy/b9.log"), "Policy checks")
    diag = diagnose_ipc.check(read(folder/"policy/selfcheck-b9.json"), manifest)
    require(diag == read(folder/"policy/selfcheck-b9.log"), "Publication diagnostics")
    print("PASS composition, both test suites, policy and published diagnostics", checks, diag)
    transport = folder / "transport"
    require(verify_recovery.replay(transport,"b9") == read(transport/"replay-b9.json"), "Recovery")
    for tag in ("b4","b8","b9"):
        busy = "owner_unavailable" if tag == "b4" else "owner_busy"
        result = {k:verify_receiver.check(transport/f"{tag}-receiver-{k}.log",busy) for k in ("managed","aot")}
        require(result == read(transport/f"receiver-{tag}.json"), "Receiver replay")
    print("PASS in-memory timing and queue accounting, Windows receiver fixture b4/b8/b9")
    series = folder / "series"
    abba = compare_series.compare(series, ["pair-1-b4","pair-2-b5","pair-3-b5","pair-4-b4"])
    require(abba == read(series/"comparison.json"), "Paired visits")
    for mode, value in broker_series.replay(series/"candidate-b9").items():
        require(value["n"] == 165, "Visit count")
    for raw in (series/"candidate-b9/series.jsonl").read_bytes().splitlines():
        event = decode(raw)
        if event.get("event") == "start":
            files = manifest["managed"] if event["mode"] == "managed" else {"AL.Runtime.exe":manifest["aot"]}
            require(event["exe"] == files["AL.Runtime.exe"] and
                    event["libraries"] == {p:v for p,v in files.items() if p.endswith(".dll")}, "Visit builds")
    result = broker_continuity.replay(series/"continuity-b9.jsonl",manifest)
    require(result == read(series/"continuity-b9.log"), "Continuity replay")
    print("PASS paired visits and 2 x 10 minutes of CLI continuity, replay only")
    for mode, values in result.items():
        if values["investigate"]:
            print("REVIEW resource change", mode, values["delta"])


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--archive", action="store_true", help="Compare the runtime to the archived source snapshot")
    verify(parser.parse_args().archive)
