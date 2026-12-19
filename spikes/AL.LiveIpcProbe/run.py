"""One uninterrupted series. Never overwrite or silently retry a failed observation."""
from pathlib import Path
import subprocess
import datetime
import hashlib
import json
import sys

ROOT = Path(__file__).resolve().parents[2]
MODES = "flow resume abort resume abort flow abort flow resume".split()


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def manifest(exe, history):
    base = ROOT / "spikes"
    sources = [*(base / "AL.LiveIpcProbe").glob("*.cs*"), *(base / "AL.PidHistory").glob("*.cs"),
               *(base / "AL.PtyProbe").glob("*.cs"), base / "AL.IpcProbe/DataSource.cs",
               base / "AL.IpcProbe/Frames.cs", history]
    if exe.stem == "AL.PackedIpcProbe":
        sources.extend((base / "AL.PackedIpcProbe").glob("*.cs*"))
    return dict(dll=sha(exe.with_suffix(".dll")), exe=sha(exe),
                inputs={p.relative_to(ROOT).as_posix():sha(p) for p in sorted(sources)},
                start=datetime.datetime.now(datetime.timezone.utc).isoformat())


def main(exe, target):
    history = ROOT / "docs/evidence/IT-0008B/pid/history.json"
    target.mkdir()
    (target/"inputs.json").write_text(json.dumps(manifest(exe, history), indent=2))
    for num, mode in enumerate(MODES, 1):
        p = subprocess.run([exe, mode, history], capture_output=True, timeout=52)
        out = target / f"{num:02}-{mode}"
        if p.stderr:
            out.with_suffix(".log").write_bytes(p.stderr.replace(str(ROOT).encode(), b"<AL>"))
        if p.stdout:
            out.with_suffix(".json").write_bytes(p.stdout)
        if p.returncode != 0 or p.stderr:
            raise RuntimeError(f"Unconfirmed {out.name}, exit {p.returncode}: {p.stderr[:600]!r}")
        data = json.loads(p.stdout)
        reply = data["Client"]["Trace"][-1]["Response"]
        print(num, mode, reply["Stop"], data["Owner"]["Start"]["Process"]["Reused"], flush=True)
        if reply["Stop"]["ActiveAfter"] != 0 or reply["Stop"]["Exit"] != 79:
            raise RuntimeError("Unconfirmed cleanup")


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(strict=True), Path(sys.argv[2]))
