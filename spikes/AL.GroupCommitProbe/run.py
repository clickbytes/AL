"""Collect an ordered set of isolated job observations. Abort on uncertain cleanup."""
from datetime import datetime, timezone
from hashlib import sha256
import json
from pathlib import Path
import shutil
import subprocess
import sys
import xml.etree.ElementTree as ET
from verify import ORDER, name, check_run, summarize

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
PLAN = ROOT / "docs/evidence/IT-0008C/group-commit"


def digest(path):
    return sha256(path.read_bytes()).hexdigest()


def manifest(executable, shell):
    base = PLAN / "baseline.sha256"
    files = [PLAN / "plan.md", PLAN / "addendum.md", base]
    reference = {}
    for entry in base.read_text().splitlines():
        expected, relative = entry.split("  ", 1)
        reference[(ROOT / relative).resolve()] = expected.lower()
    project = HERE / "AL.GroupCommitProbe.csproj"
    for selector in ET.parse(project).findall(".//Compile"):
        for relative in selector.attrib["Include"].split(";"):
            path = (HERE / relative).resolve()
            if digest(path) != reference[path]:
                raise ValueError(f"Changed shared source: {relative}")
            files.append(path)
    files.extend(f for f in HERE.iterdir() if f.suffix in (".cs", ".csproj", ".py"))
    return dict(started=datetime.now(timezone.utc).isoformat(), order=ORDER,
                executable=digest(executable), dll=digest(executable.with_suffix(".dll")),
                published={p.name: digest(p) for p in executable.parent.iterdir() if p.is_file()},
                pwsh=digest(shell), python=sys.version,
                inputs={p.relative_to(ROOT).as_posix(): digest(p) for p in sorted(files)})


def run(executable, directory):
    shell = shutil.which("pwsh.exe")
    if not shell:
        raise RuntimeError("PowerShell 7 required")
    info = manifest(executable, Path(shell))
    directory.mkdir(exist_ok=False)
    (directory / "manifest.json").write_text(json.dumps(info, indent=2) + "\n", encoding="utf-8")
    keys = set()
    for i, (limit, control) in enumerate(ORDER, 1):
        stem = name(i, limit, control)
        args = [executable, str(limit), "control" if control else "limit", shell]
        with (directory / (stem + ".json")).open("xb") as output:
            result = subprocess.run(args, stdout=output, stderr=subprocess.PIPE, timeout=55)
        (directory / (stem + ".exit")).write_text(f"{result.returncode}\n")
        if result.stderr:
            (directory / (stem + ".stderr")).write_bytes(result.stderr)
            raise RuntimeError("Unexpected diagnostics")
        data = json.loads((directory / (stem + ".json")).read_bytes())
        if result.returncode or data["probeSha256"].lower() != info["dll"]:
            raise ValueError(f"{stem}: collection failed: {data.get('failure')}")
        row = check_run(data, limit, control)
        if data["completionKey"] in keys:
            raise ValueError("Completion key reused")
        keys.add(data["completionKey"])
        print(stem, row["accepted"], row["attribution"], flush=True)
    summary = summarize(directory)
    (directory / "summary.json").write_text(json.dumps(summary, indent=2) + "\n")
    print("Packet:", summary["packetPrediction"], "above cap:", summary["aboveCapCount"])


if __name__ == "__main__":
    run(Path(sys.argv[1]).resolve(strict=True), Path(sys.argv[2]))
