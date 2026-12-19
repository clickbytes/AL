"""Rehydrate only the pinned task and exercise the real CLI on disposable copies."""
import hashlib
import json
from pathlib import Path
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[4]
HERE = Path(__file__).resolve().parent
VERSION = "ab99d2676efeca27aaa1483494ee6a8d4bccd8b5ae89aebdce8381b27da0d4fd"


def check(ok, label):
    if not ok:
        raise ValueError(label)


def run(dll, root):
    def stage(relative, digest):
        path = (root/relative).resolve()
        source = (ROOT/relative).resolve(strict=True)
        check(path.is_relative_to(root) and source.is_relative_to(ROOT), "Outside root")
        data = source.read_bytes()
        if digest:
            check(hashlib.sha256(data).hexdigest() == digest, relative)
        path.parent.mkdir(parents=True, exist_ok=True)
        with path.open("xb") as file:
            file.write(data)

    before = json.loads((HERE/"current.json").read_bytes())
    check(len(before["inputs"]) == 287, "Expected 287 inputs")
    for item in before["inputs"]:
        stage(item["path"], item["sha256"])
    store = root/"docs/handoffs"
    stage("docs/handoffs/"+VERSION+".json", None)
    (store/"current.json").write_bytes((HERE/"head.json").read_bytes())

    def verify(expected, path=None):
        p = subprocess.run(["dotnet",dll,"handoff",root,store],capture_output=True,timeout=10)
        if not p.stdout: raise ValueError(p.stderr[:320])
        state = json.loads(p.stdout)
        print(expected, p.returncode, state["status"], state.get("differences"))
        check(state["version"] == VERSION and state["status"] == expected, "Status")
        check((p.returncode == 0) == (expected == "CURRENT"), "Exit")
        if expected == "CURRENT":
            check(state["brief"] == (root/before["note"]).read_bytes().decode("utf8"), "Note")
        else:
            check("brief" not in state and [d["path"] for d in state["differences"]] == [path], "Diff")

    previous = json.loads((store/"current.json").read_bytes())["previous"]
    seen = {VERSION}
    while previous:
        check(len(previous) == 64 and len(bytes.fromhex(previous)) == 32 and previous not in seen,
              "Invalid history link")
        seen.add(previous)
        partial = subprocess.run(["dotnet",dll,"handoff",root,store],capture_output=True,timeout=10)
        check(partial.returncode != 0 and not partial.stdout and previous.encode() in partial.stderr,
              "Unverified predecessor")
        print("Missing predecessor refused",previous[:12],partial.returncode)
        stage("docs/handoffs/"+previous+".json", None)
        previous = json.loads((store/(previous+".json")).read_bytes())["head"]["previous"]
    check(len(seen) == 4, "Expected four revisions")
    verify("CURRENT")
    for relative, expected in (("src/AL.Runtime/Dispatch/Measurement.cs","STALE"),
                               ("docs/evidence/IT-0008C/detach/long-01/pty.bin","MISSING"),
                               ("src/AL.Runtime/Broker/Added.cs","STALE"),
                               ("src/AL.Runtime/NewFeature/Added.cs","CURRENT")):
        dest = root/relative
        dest.parent.mkdir(parents=True,exist_ok=True)
        original = dest.read_bytes() if dest.exists() else None
        if expected == "MISSING":
            dest.unlink()
        else:
            dest.write_bytes((original or b"")+b"// scope test")
        verify(expected, relative)
        if original is None:
            dest.unlink()
        else:
            dest.write_bytes(original)
    verify("CURRENT")


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as work:
        run(Path(sys.argv[1]).resolve(strict=True),Path(work).resolve())
