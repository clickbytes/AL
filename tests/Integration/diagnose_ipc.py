"""Verify fixed self-diagnostics of the published EXEs, with no target or user data."""
import json
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

from broker_race import decode, guid, require
from broker_series import sha


def check(rows, manifest):
    expected = [dict(error=error, before=i, afterDenial=i, afterControl=i+1)
                for i,error in enumerate(("invalid_json","frame_size","unknown_peer"))]
    generations = set()
    for mode, row in zip(("managed","aot","standalone"), rows, strict=True):
        files = manifest["managed"] if mode == "managed" else {"AL.Runtime.exe":manifest["aot"]}
        require(row["mode"] == mode and row["exe"] == files["AL.Runtime.exe"] and
                row["libraries"] == {p:v for p,v in files.items() if p.endswith(".dll")}, "Publication")
        result = row["result"]
        generation = guid(result["generation"])
        require(generation not in generations and result["checks"] == expected, "Diagnostic failed")
        generations.add(generation)
    return dict(passed=len(generations), checks=3*len(generations))


def run(exe, mode):
    process = subprocess.run([exe, "diagnose", "ipc"], cwd=exe.parent,
        stdin=subprocess.DEVNULL, capture_output=True, timeout=16)
    require(not process.stderr and process.returncode == 0, (mode, process.stderr))
    return dict(mode=mode, exe=sha(exe), libraries={p.name:sha(p) for p in exe.parent.glob("*.dll")},
                result=decode(process.stdout))


if __name__ == "__main__":
    if len(sys.argv) not in (3,5):
        raise SystemExit("diagnose_ipc.py [MANAGED AOT] MANIFEST REPORT")
    manifest = decode(Path(sys.argv[-2]).read_bytes())
    path = Path(sys.argv[-1])
    if len(sys.argv) == 5:
        managed, native = [Path(p).resolve(strict=True) for p in sys.argv[1:3]]
        rows = [run(managed,"managed"),run(native,"aot")]
        with tempfile.TemporaryDirectory() as work:
            standalone = Path(work)/native.name
            shutil.copyfile(native,standalone)
            rows.append(run(standalone,"standalone"))
            require(list(Path(work).iterdir()) == [standalone], "Unexpected output files")
        with path.open("x", encoding="utf-8") as output:
            json.dump(rows,output,indent=2)
    print(json.dumps(check(decode(path.read_bytes()),manifest)))
