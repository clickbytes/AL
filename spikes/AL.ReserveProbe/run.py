"""Launch a fresh bounded series and retain the original outputs, including failures."""
from datetime import datetime, timezone
from hashlib import sha256
import json
from pathlib import Path
import shutil
import subprocess
import sys
from verify import ORDER, check_run, summarize

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
PLAN = ROOT / "docs/evidence/IT-0008B/memory"


def digest(path):
    return sha256(path.read_bytes()).hexdigest()


def manifest(executable, shell):
    base = PLAN / "baseline.sha256"
    files = [PLAN / "plan.md", base]
    for entry in base.read_text().splitlines():
        expected, relative = entry.split("  ", 1)
        if relative.startswith("spikes/AL.PtyProbe/"):
            path = ROOT / relative
            if digest(path) != expected.lower():
                raise ValueError(f"Changed shared source: {relative}")
            files.append(path)
    if set((ROOT / "spikes/AL.PtyProbe").glob("*.cs")) - set(files):
        raise ValueError("Unexpected shared source files")
    files.extend(f for f in HERE.iterdir() if f.suffix in (".cs", ".csproj", ".py"))
    return dict(started=datetime.now(timezone.utc).isoformat(), order=ORDER,
                executable=digest(executable), dll=digest(executable.with_suffix(".dll")),
                pwsh=digest(shell), python=sys.version,
                inputs={p.relative_to(ROOT).as_posix(): digest(p) for p in sorted(files)})


def run(executable, directory):
    shell = shutil.which("pwsh.exe")
    if not shell:
        raise RuntimeError("PowerShell 7 required")
    info = manifest(executable, Path(shell))
    directory.mkdir(exist_ok=False)
    (directory / "manifest.json").write_text(json.dumps(info, indent=2) + "\n", encoding="utf-8")
    for number, variant in enumerate(ORDER, 1):
        stem = f"{number:02}-{variant}"
        with (directory / (stem + ".json")).open("xb") as output:
            result = subprocess.run([executable, variant, shell], stdout=output,
                                    stderr=subprocess.PIPE, timeout=55)
        (directory / (stem + ".exit")).write_text(f"{result.returncode}\n")
        if result.stderr:
            (directory / (stem + ".stderr")).write_bytes(result.stderr)
            raise RuntimeError("Probe produced diagnostics")
        data = json.loads((directory / (stem + ".json")).read_bytes())
        if data["probeSha256"].lower() != info["dll"]:
            raise ValueError("Unexpected binary")
        row = check_run(data, result.returncode, variant)
        print(stem, row, flush=True)
    summary = summarize(directory)
    (directory / "summary.json").write_text(json.dumps(summary, indent=2) + "\n")
    print("Diagnostic:", summary["hypothesis"], "above cap:", summary["aboveCapCount"])


if __name__ == "__main__":
    run(Path(sys.argv[1]).resolve(strict=True), Path(sys.argv[2]))
