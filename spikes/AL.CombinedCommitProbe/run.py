"""Exclusive-host collection. The runner never retries a failed observation."""
from datetime import datetime, timezone
import json
from pathlib import Path
import shutil
import subprocess
import sys
import xml.etree.ElementTree as ET

from audit import GROUP, HERE, ORDER, PLAN, ROOT, audit, digest, frozen_inputs, replay


def manifest(executable, shell):
    project = HERE / "AL.CombinedCommitProbe.csproj"
    files = [PLAN / "plan.md", PLAN / "revision.md", GROUP / "verify.py", GROUP / "observations.py"]
    for selector in ET.parse(project).findall(".//Compile"):
        files.extend((HERE / src).resolve() for src in selector.attrib["Include"].split(";"))
    files.extend(f for f in HERE.iterdir() if f.suffix in (".cs", ".csproj", ".py"))
    return dict(started=datetime.now(timezone.utc).isoformat(), order=ORDER,
                executable=digest(executable), dll=digest(executable.with_suffix(".dll")),
                published={p.name: digest(p) for p in executable.parent.iterdir() if p.is_file()},
                cmd=[str(executable), "<mode>", str(shell)], python=sys.version, pwsh=digest(shell),
                inputs={p.relative_to(ROOT).as_posix(): digest(p) for p in sorted(files)})


def save(path, data):
    path.write_text(json.dumps(data, indent=2) + "\n", encoding="utf-8")


def run(executable, directory):
    shell = shutil.which("pwsh.exe")
    if not shell:
        raise RuntimeError("PowerShell 7 required")
    info = manifest(executable, Path(shell))
    if info["inputs"] != frozen_inputs():
        raise ValueError("Source or preregistration differs from reviewed inputs")
    directory.mkdir(exist_ok=False)
    save(directory / "manifest.json", info)
    try:
        for i, mode in enumerate(ORDER):
            stem = directory / f"{i:02}-{mode}"
            with stem.with_suffix(".json").open("xb") as output:
                result = subprocess.run([executable, mode, shell], stdout=output,
                                        stderr=subprocess.PIPE, timeout=65)
            stem.with_suffix(".exit").write_text(f"{result.returncode}\n")
            if result.stderr:
                stem.with_suffix(".stderr").write_bytes(result.stderr)
                raise RuntimeError("Unexpected diagnostics")
            data = json.loads(stem.with_suffix(".json").read_bytes())
            if data["probeSha256"].lower() != info["dll"]:
                raise RuntimeError("Changed assembly")
            row = audit(data, mode, result.returncode)
            print(stem.name, row.get("startupCleanup") or row["memory"]["v2"], flush=True)
            if i and (row["cpu"]["status"] != "PASS" or row["memory"]["observedExcess"]):
                raise RuntimeError("Safety boundary failed")
        save(directory / "summary.json", replay(directory))
    finally:
        lines = [f"{digest(p)}  {p.name}\n" for p in sorted(directory.iterdir()) if p.is_file()]
        (directory / "data.sha256").write_text("".join(lines), encoding="utf-8")


if __name__ == "__main__":
    run(Path(sys.argv[1]).resolve(strict=True), Path(sys.argv[2]))
