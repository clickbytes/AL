"""Reproduce the Windows R00 spike evidence. This never approves a release."""
import argparse
from datetime import datetime, timezone
from pathlib import Path
import shutil
import tempfile

from observations import capture, cpu_series, replay_ipc, save, verify
from publication import digest, publish


def run(contracts, shell, log, work, cpu):
    manifest, programs = publish(work, contracts, log)
    manifest["scripts"] = {p.name: digest(p) for p in sorted(Path(__file__).parent.glob("*.py"))}
    manifest["utc"] = datetime.now(timezone.utc).isoformat()
    save(log / "manifest.json", manifest)
    verify(work / "src/AL.AotProbe/verify.py", log / "aot.log", work)
    print("AOT + managed PASS", flush=True)
    exe = programs["pty"]
    capture(exe, shell, log / "pty.json")
    capture(exe, shell, log / "containment.json", "--containment")
    for mode in ("session", "session15"):
        capture(exe, shell, log / f"{mode}.json", "--measure", mode)
    for i in range(1, 4):
        capture(exe, shell, log / f"crash-{i}.json", "--crash")
    memory = capture(exe, shell, log / "memory-detail.json", "--measure", "memory-detail")
    replay_ipc(programs["ipc"], work / "src/AL.IpcProbe/verify.py", log)
    comparison = cpu_series(exe, shell, log) if cpu else {"comparison": "NOT RUN"}
    save(log / "summary.json", {"memory": memory["status"], "cpu": comparison,
                                "scope": "local R00 probes only", "R00": "OPEN"})
    if memory["status"] != "PASS":
        return 1
    return 0 if comparison["comparison"] == "PASS" else 3


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("contracts", type=Path, help="clean ModuleApps 0.3.0 checkout")
    parser.add_argument("output", type=Path, help="new directory for evidence")
    parser.add_argument("--cpu", action="store_true", help="include six 12-second CPU stress trials")
    args = parser.parse_args()
    shell = shutil.which("pwsh.exe")
    if not shell:
        parser.error("PowerShell 7 required")
    log = args.output.resolve()
    log.mkdir(parents=True, exist_ok=False)
    with tempfile.TemporaryDirectory(prefix="AL-R00-") as directory:
        return run(args.contracts, Path(shell).resolve(), log, Path(directory), args.cpu)


if __name__ == "__main__":
    raise SystemExit(main())
