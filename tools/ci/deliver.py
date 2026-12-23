"""Package the published stage, describe and verify the archive, and keep the newest deliveries.

The three steps are those of "Maintainer verification" in docs/guides/preview-candidate.md, run with the tools
of the tested commit. Nothing leaves the build machine.
"""
import argparse
import datetime
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import sys

import commands

# The one place for the candidate version. See docs/guides/preview-candidate.md.
VERSION = "0.1.0-preview.1"
KEEP = 5
COMMIT = re.compile("[0-9a-f]{40}")


class DeliveryError(Exception):
    pass


def folder(root, commit):
    return Path(root) / "delivered" / commit


def read(root, commit):
    try:
        return json.loads((folder(root, commit) / "delivery.json").read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return None


def prune(root, keep, made):
    """Remove the oldest deliveries, never `made`. Folders without a delivery record are left alone."""
    others = []
    for entry in (Path(root) / "delivered").iterdir():
        if entry.name != made and entry.is_dir() and COMMIT.fullmatch(entry.name):
            data = read(root, entry.name)
            if data:
                others.append((data["finished"], entry))
    for _, entry in sorted(others, reverse=True)[max(keep, 1) - 1:]:
        shutil.rmtree(entry)


def step(run, source, script, *arguments):
    done = run([sys.executable, "-B", str(Path(source) / "tools/r02" / script), *map(str, arguments)], cwd=str(source))
    if done.code:
        tail = "\n".join((done.output + done.error).strip().splitlines()[-12:])
        raise DeliveryError(f"{Path(script).name} failed with exit {done.code}\n{tail}")


def deliver(root, source, stage, acceptance, commit, tree, nuget_cache, version=VERSION, keep=KEEP,
            run=commands.run, now=None):
    target = folder(root, commit)
    staging = target.with_name(".new-" + commit)
    target.parent.mkdir(parents=True, exist_ok=True)
    shutil.rmtree(staging, ignore_errors=True)
    try:
        step(run, source, "Release/preview_package.py", stage, staging, "--version", version, "--source-commit", commit)
        archive = staging / f"AL-{version}-win-x64.zip"
        checksum = (staging / "SHA256SUMS").read_text(encoding="utf-8").split()[0]
        step(run, source, "Release/preview_bom.py", stage, archive, staging / "bom.cdx.json", "--nuget-cache", nuget_cache)
        step(run, source, "verify_preview_zip.py", archive, checksum, stage, acceptance, "--source-commit", commit)
        with archive.open("rb") as stream:
            if hashlib.file_digest(stream, "sha256").hexdigest() != checksum:
                raise DeliveryError("The archive changed during verification.")
        finished = (now or datetime.datetime.now(datetime.timezone.utc)).isoformat()
        data = dict(commit=commit, tree=tree, version=version, archive=archive.name, sha256=checksum, finished=finished)
        (staging / "delivery.json").write_text(json.dumps(data, indent=2) + "\n", encoding="utf-8")
        if target.exists():
            shutil.rmtree(target)
        staging.rename(target)
    finally:
        shutil.rmtree(staging, ignore_errors=True)
    prune(root, keep, commit)
    return target / archive.name


def prepare(environment):
    """Make the release tools work when started from PowerShell 7 on a repository of another owner."""
    # Windows PowerShell, which reads the file versions, cannot load the modules of PowerShell 7.
    environment.pop("PSModulePath", None)
    count = int(environment.get("GIT_CONFIG_COUNT", "0"))
    environment.update({f"GIT_CONFIG_KEY_{count}": "safe.directory", f"GIT_CONFIG_VALUE_{count}": "*",
                        "GIT_CONFIG_COUNT": str(count + 1)})


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("root", "source", "stage", "acceptance"):
        parser.add_argument("--" + name, type=Path, required=True)
    parser.add_argument("--commit", required=True)
    parser.add_argument("--tree", required=True)
    parser.add_argument("--version", default=VERSION)
    parser.add_argument("--keep", type=int, default=KEEP, help="number of deliveries to keep")
    options = parser.parse_args()
    cache = os.environ.get("NUGET_PACKAGES") or str(Path.home() / ".nuget" / "packages")
    prepare(os.environ)
    try:
        print(deliver(options.root, options.source, options.stage, options.acceptance, options.commit, options.tree,
                      cache, options.version, options.keep))
    except (DeliveryError, OSError) as error:
        print(f"Delivery failed: {error}")
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
