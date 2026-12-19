"""Validate the IT-0008 archive without starting any Windows workloads."""
import base64
import json
from pathlib import Path
from statistics import median
import subprocess
import sys

from combined import verify as check_combined
from publication import digest, PIN, ROOT
from validation import check_refusal

EVIDENCE = ROOT / "docs/evidence/IT-0008"


def require(condition, detail):
    if not condition:
        raise ValueError(detail)


def read(path):
    return json.loads(path.read_bytes())


def check_hashes(root, manifest):
    entries = manifest.read_text(encoding="utf-8").splitlines()
    require(entries, "No checksums")
    seen = set()
    for entry in entries:
        expected, relative = entry.split("  ", 1)
        file = (root / relative).resolve(strict=True)
        require(file.is_relative_to(root.resolve()) and file not in seen, "Unexpected path " + relative)
        require(digest(file) == expected, "SHA-256 mismatch " + relative)
        seen.add(file)
    return len(seen)


def check_build(folder):
    manifest = read(folder / "manifest.json")
    require(manifest["moduleApps"] == PIN, "ModuleApps baseline mismatch")
    if folder.name == "attempt-02":
        sources = {p.relative_to(ROOT / "spikes").as_posix(): digest(p)
                   for name in ("AL.AotProbe", "AL.IpcProbe", "AL.PtyProbe")
                   for p in (ROOT / "spikes" / name).iterdir()
                   if p.suffix in {".csproj", ".cs", ".py"}}
        require(sources == manifest["sources"], "Current probe source differs from final build")
        for filename, expected in manifest["scripts"].items():
            require(digest(ROOT / "tools/r00" / filename) == expected, filename)
    log = (folder / "aot.log").read_text(encoding="utf-8").splitlines()
    require(sum(line.startswith("PASS ") for line in log) == 24, "Incomplete AOT or managed run")
    for mode in ("aot", "managed"):
        require("exe sha256 " + manifest["executables"][mode] in log, "Missing " + mode + " hash")
    return manifest["executables"]["pty.dll"]


def check_cpu(folder, binary):
    rates = {5: [], 15: []}
    for i, cap in enumerate([5, 15, 15, 5, 5, 15], start=1):
        path = folder / f"{i}-cpu{cap}.json"
        d = read(path)
        require(d["mode"] == f"cpu{cap}" and d["status"] == "PASS", path)
        require(d["beforeResume"]["cpuRate"] == 100 * cap and d["activeAfter"] == 0, path)
        require(d["probeSha256"].lower() == binary and d["sameProcesses"], path)
        samples = d["cpu"]["samples"]
        a, b = samples[0], samples[-1]
        span = b["elapsed100ns"] - a["elapsed100ns"]
        require(a["elapsed100ns"] >= 20_000_000 and span >= 100_000_000, path)
        require(b["counter"] > a["counter"] and all(s["active"] == 2 for s in samples), path)
        used = sum(b[k] - a[k] for k in ("user100ns", "kernel100ns"))
        pct = used * 100 / (span * d["logicalProcessors"])
        require(0 < pct <= cap + 2 and abs(pct - d["cpu"]["meanPercent"]) < 1e-8, path)
        rates[cap].append(pct)
    gap = median(rates[15]) - median(rates[5])
    summary = read(folder / "summary.json")
    require(summary["memory"] == "FAIL" and summary["R00"] == "OPEN", summary)
    require(gap >= 3 and abs(summary["cpu"]["differencePoints"] - gap) < 1e-8, summary)
    return gap


def check_tree(folder, binary):
    result = read(folder / "containment.json")
    require(result["status"] == "PASS" and result["probeSha256"].lower() == binary, folder)
    denied = result["negative"]
    require(denied["assignmentError"] == 5 and not denied["resumed"]
            and not denied["markerCreated"] and denied["activeAfter"] == 0, denied)
    accepted = result["positive"]
    require(accepted["rootMemberBeforeResume"] and accepted["childMember"]
            and accepted["activeWithChild"] == 2 and accepted["activeAfter"] == 0, accepted)
    for i in range(1, 4):
        crash = read(folder / f"crash-{i}.json")
        require(crash["status"] == "PASS" and not crash["emergencyStops"], crash)
        require(crash["rejectedStale"] and crash["acceptedCurrent"] and crash["operations"] == 1, crash)
        require(crash["liveBeforeCrash"] and max(crash["rootExitMs"], crash["childExitMs"]) <= 5000, crash)
    for mode in ("session", "session15"):
        d = read(folder / (mode + ".json"))
        require(d["status"] == "PASS" and d["sameProcesses"] and d["activeAfter"] == 0, mode)
        require(d["probeSha256"].lower() == binary and d["mode"] == mode, mode)
        require([v["forcedExit"] for v in d["visits"]] == [False, True, False], mode)
        require(all(v["counterAfterExit"] < v["counterWhileDetached"] for v in d["visits"]), mode)
    memory = read(folder / "memory-detail.json")
    require(memory["probeSha256"].lower() == binary and memory["status"] == "FAIL", folder)
    check_refusal(memory)


def check_script(script, *args):
    run = subprocess.run([sys.executable, "-B", ROOT / script, *args], timeout=30,
                         capture_output=True, text=True)
    require(run.returncode == 0, run.stderr or run.stdout)
    return run.stdout.splitlines()[-1]


def main():
    count = check_hashes(ROOT, EVIDENCE / "al/archive.sha256")
    for group in ("combined", "pid"):
        check_hashes(ROOT, EVIDENCE / group / "inputs.sha256")
    print(f"Checked {count} archived files plus identity and combined inputs.")
    seed = read(ROOT / "docs/evidence/IT-0003/al/pty-01.json")["Tui"]
    for folder in (EVIDENCE / "al/attempt-01", EVIDENCE / "al/attempt-02"):
        binary = check_build(folder)
        check_tree(folder, binary)
        gap = check_cpu(folder, binary)
        pty = read(folder / "pty.json")
        require(pty["status"] == "PASS" and base64.b64decode(pty["Tui"]) == base64.b64decode(seed), folder)
        check_script("spikes/AL.IpcProbe/verify.py", folder / "ipc", folder / "pty.json")
        print(f"{folder.name}: 24 typed cases, 6 IPC, 3 crashes, CPU gap {gap:.3f} pp, GOV-03 FAIL")
    for number in ("01", "02", "03"):
        check_combined(EVIDENCE / f"combined/{number}.json")
    print(check_script("spikes/AL.CommitProbe/verify.py", EVIDENCE / "retry/attempt-01"))
    print("Archive consistent. R00 OPEN. No new workload executed.")


if __name__ == "__main__":
    main()
