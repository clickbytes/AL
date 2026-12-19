"""Exercise R02 scope on an unmodified, trusted S5 workspace snapshot."""
import hashlib
import json
from pathlib import Path
import subprocess
import sys
import tempfile

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "SoftwareGraph"))
from verify_workspace import copy_inputs, require


def exercise(dll, source, root):
    manifest, chain = copy_inputs(source, root)
    print("base", chain[0], "inputs", len(manifest["inputs"]))

    def check(expected):
        result = subprocess.run(["dotnet", dll, "handoff", root, "docs/handoffs"],
                                cwd=root, capture_output=True, timeout=30)
        require(result.returncode == (0 if expected == "CURRENT" else 3), result.stderr[:120])
        value = json.loads(result.stdout)
        require(value["status"] == expected and value["version"] == chain[0], expected)
        require(bool(value.get("brief")) == (expected == "CURRENT"), "brief")
        print(expected, end=" ")

    check("CURRENT")
    tool = root / "tools/SoftwareGraph/Program.cs"
    before = tool.read_bytes()
    print("only Program.cs", hashlib.sha256(before).hexdigest())
    tool.write_bytes(before + b"\n// scope fixture\n")
    check("STALE")
    tool.write_bytes(before)
    check("CURRENT")
    for folder in ("src/AL.Desktop", "src/AL.Session.Contracts", "src/AL.Session.Transport",
                   "src/AL.Session.Client", "src/AL.SessionHost", "src/AL.Terminal",
                   "tests/Integration/TerminalFixture", "tests/Integration/AL.SessionProbe",
                   "tests/Unit/AL.Terminal.Tests", "tests/Unit/AL.Desktop.Tests"):
        print(folder)
        target = root / folder / "ScopeFixture.cs"
        target.parent.mkdir(exist_ok=True, parents=True)
        with target.open("x") as stream:
            stream.write("// scope fixture")
        check("STALE")
        target.unlink()
        check("CURRENT")
    print("OK")


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as work:
        exercise(Path(sys.argv[1]).resolve(strict=True), Path(sys.argv[2]).resolve(strict=True), Path(work))
