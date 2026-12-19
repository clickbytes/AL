"""Supervise the synthetic detached session. Never overwrite an earlier observation."""
from pathlib import Path
import datetime
import hashlib
import json
import shutil
import subprocess
import sys

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
CORE = "fe00c8d7510e1fdac396e24c48fb263823692a4d0e26304c35b34c8e021d3911"


def sha(p):
    return hashlib.sha256(p.read_bytes()).hexdigest()


def stamp():
    return datetime.datetime.now(datetime.timezone.utc).isoformat()


def run(exe, mode, path):
    shell = Path(shutil.which("pwsh.exe")).resolve(strict=True)
    lib = exe.with_name("Devolutions.Terminal.Core.dll")
    if sha(lib) != CORE:
        raise ValueError("Unexpected VT implementation")
    sources = [*sorted(HERE.glob("*.cs*")), HERE/"run.py", HERE.parent/"AL.PackedIpcProbe/Frames.cs",
               *sorted((HERE.parent/"AL.PtyProbe").glob("*.cs"))]
    path.mkdir()
    manifest = dict(mode=mode, start=stamp(), core=sha(lib), shell=sha(shell),
                    dll=sha(exe.with_suffix(".dll")), exe=sha(exe),
                    inputs={p.relative_to(ROOT).as_posix():sha(p) for p in sources})
    (path/"manifest.json").write_text(json.dumps(manifest,indent=2))
    with (path/"trace.jsonl").open("xb") as trace, (path/"pty.bin").open("xb") as raw:
        p = subprocess.run([exe,mode,shell],stdout=trace,stderr=raw,stdin=subprocess.DEVNULL,
                           timeout=100 if mode=="pilot" else 1920)
    end = dict(end=stamp(),exit=p.returncode,stream=sha(path/"pty.bin"),trace=sha(path/"trace.jsonl"))
    (path/"end.json").write_text(json.dumps(end,indent=2))
    print(end,flush=True)
    if p.returncode:
        raise ValueError("Review partial session and cleanup before proceeding")
    subprocess.run([exe,"replay",path],check=True,timeout=60)


if __name__=="__main__":
    if len(sys.argv)!=4 or sys.argv[2] not in ("pilot","long"):
        raise SystemExit("run.py EXE pilot|long NEW_FOLDER")
    run(Path(sys.argv[1]).resolve(strict=True), sys.argv[2], Path(sys.argv[3]))
