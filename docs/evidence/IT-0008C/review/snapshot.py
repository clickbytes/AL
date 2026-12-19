"""Black-box review of SG04-C01. All data is generated in a new temporary directory."""
import json
from pathlib import Path
import subprocess
import sys
import tempfile


def review(root, cli):
    def invoke(command, *args):
        run = subprocess.run(["dotnet", cli, command, root, *args], cwd=root,
                             capture_output=True, timeout=15)
        if run.returncode not in (0, 1, 3, 4):
            raise RuntimeError(run.stderr)
        return json.loads(run.stdout) if run.stdout else {"status": "ERROR"}

    def save(name, value):
        (root / name).write_bytes(json.dumps(value).encode())

    (root / "app").mkdir()
    for path in ("START.MD", "note.md", "data.txt", "app/Main.cs"):
        (root / path).write_text(path, encoding="utf-8")
    spec = dict(schema=1, iteration="IT-0008C", task="AL/task/test", note="note.md",
                include=["data.txt"], watch=[dict(folder="app", extensions=[".cs", ".py"])])
    save("scope.json", spec)
    original = invoke("snapshot", "scope.json")
    save("baseline.json", original)
    first = invoke("publish", "store", "baseline.json", "none")
    (root / "app/Added.py").touch()
    (root / "data.txt").write_text("changed", encoding="utf-8")
    print("original:", invoke("handoff", "store"))

    narrowed = original | dict(watch=[dict(folder="app", extensions=[".cs"])],
                               inputs=[i for i in original["inputs"] if i["path"] != "data.txt"])
    save("narrow.json", narrowed)
    print("narrow:", invoke("resume", "narrow.json"))
    print("publish narrowed:", invoke("publish", "store", "narrow.json", first["version"]))
    print("selected:", invoke("handoff", "store"))
    (root / "note.md").write_bytes(b"")
    save("empty.json", invoke("snapshot", "scope.json"))
    print("empty note:", invoke("resume", "empty.json"))


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as work:
        review(Path(work), Path(sys.argv[1]).resolve(strict=True))
