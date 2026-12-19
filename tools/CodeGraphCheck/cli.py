"""Read-only process boundary for the pinned Windows CLI and SoftwareGraph."""
import hashlib
import json
import os
from pathlib import Path
import subprocess
import time


ROOT = Path(__file__).resolve().parents[2]
EVIDENCE = ROOT / "docs/evidence/IT-0008B/cg"
REFERENCE = ROOT / "docs/evidence/IT-0001/sg/reference.json"


class Unavailable(Exception):
    pass


def has_index(root):
    directory = root / ".codegraph"
    database = directory / "codegraph.db"
    if not directory.exists():
        return False
    if (directory.resolve() != directory or database.resolve() != database
            or not database.is_file() or database.stat().st_size < 100):
        raise Unavailable("INVALID_INDEX")
    return True


def verify_inputs():
    frozen = json.loads((EVIDENCE / "frozen.json").read_bytes())
    for item in frozen["files"]:
        actual = hashlib.sha256((ROOT / item["path"]).read_bytes()).hexdigest().upper()
        if actual != item["sha256"]:
            raise Unavailable(f"STALE_INPUT {item['path']}")


def strict_object(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise Unavailable("DUPLICATE_KEY")
        result[key] = value
    return result


class Cli:
    def __init__(self, bundle, dll):
        self.node = bundle / "node.exe"
        self.entry = bundle / "lib/dist/bin/codegraph.js"
        self.dll = dll
        self.calls = []

    def _invoke(self, operation, argv):
        if not has_index(ROOT):
            raise Unavailable("NO_INDEX")
        start = time.perf_counter()
        env = dict(os.environ, CODEGRAPH_TELEMETRY="0", CODEGRAPH_NO_WATCH="1")
        env.pop("CODEGRAPH_DIR", None)
        p = subprocess.run(["rtk", "proxy", *argv], cwd=ROOT, timeout=15, env=env,
                           capture_output=True)
        self.calls.append({"operation": operation, "exit": p.returncode,
                           "wallMs": round((time.perf_counter() - start) * 1000, 2),
                           "stdoutBytes": len(p.stdout), "stderrBytes": len(p.stderr),
                           "sha256": hashlib.sha256(p.stdout).hexdigest()})
        if p.returncode or p.stderr.strip() or len(p.stdout) > 2_000_000:
            raise Unavailable(f"CLI_ERROR {operation}")
        return json.loads(p.stdout, object_pairs_hook=strict_object)

    def preflight(self):
        # A plain CLI --path can fall back to an indexed ancestor. Check this
        # exact directory first with the same predicate as the pinned CLI.
        manifest = json.loads((self.entry.parents[2] / "package.json").read_bytes())
        if manifest["version"] != "1.6.7" or manifest["name"] != "@colbymchenry/codegraph":
            raise Unavailable("UNSUPPORTED")
        script = "console.log(JSON.stringify(require(process.argv[1]).isInitialized(process.argv[2])))"
        direct = self._invoke("preflight", [self.node, "-e", script, self.entry.parents[1] / "directory.js", ROOT])
        if direct is not True:
            raise Unavailable("INVALID_INDEX")

    def read(self, operation, *args):
        if operation not in {"status", "query", "impact", "callers", "callees"}:
            raise ValueError("Unsupported read")
        location = [ROOT, "--json"] if operation == "status" else [*args, "--json", "--path", ROOT]
        return self._invoke(operation, [self.node, self.entry, operation, *location])

    def suggest(self, oracle, stamp):
        return self._invoke("suggest", ["dotnet", self.dll, "suggest", ROOT / "START.MD",
                            REFERENCE, oracle["task"], ROOT, oracle["symbol"]["name"], stamp,
                            self.node, self.entry])
