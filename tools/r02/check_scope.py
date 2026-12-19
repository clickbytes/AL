"""Exercise R02 scope on an unmodified, trusted S5 workspace snapshot."""
import hashlib
import json
from pathlib import Path, PureWindowsPath
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET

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
    inputs = {item["path"] for item in manifest["inputs"]}
    projects = [PureWindowsPath(item.attrib["Path"]).as_posix()
                for item in ET.parse(root / "AL.slnx").iter("Project")]
    require(projects and len(projects) == len(set(projects)), "empty or duplicate solution projects")
    for path in projects:
        require(path in inputs and path.startswith(("src/", "tests/")), "missing project: " + path)
        folder = Path(path).parent
        print(folder)
        target = root / folder / "ScopeFixture.cs"
        with target.open("x") as stream:
            stream.write("// scope fixture")
        check("STALE")
        target.unlink()
        check("CURRENT")
    print("OK")


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as work:
        exercise(Path(sys.argv[1]).resolve(strict=True), Path(sys.argv[2]).resolve(strict=True), Path(work))
