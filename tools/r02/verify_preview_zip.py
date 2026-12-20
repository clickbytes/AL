"""Verify an internal candidate ZIP and run Windows probes against its extracted app and matching lab."""
import argparse
import json
import shutil
import zipfile
from pathlib import Path

from publish import digest
from regression import regression, verify_bundle
from Release.preview_package import FILES


def verify(archive, expected_sha, stage, output):
    if output.resolve().is_relative_to(stage.resolve()):
        raise ValueError("Keep acceptance outputs outside the immutable stage")
    if digest(archive) != expected_sha.lower():
        raise ValueError("ZIP checksum does not match the candidate under review")
    verify_bundle(stage, "app")
    verify_bundle(stage, "lab")
    inventory = json.loads((stage / "app.json").read_bytes())
    if inventory.keys() != FILES:
        raise ValueError("Unexpected application files for this candidate")
    laboratory = json.loads((stage / "lab.json").read_bytes())
    # The lab pin manifest authorizes additional test peers; the shipped code must match.
    if any(laboratory.get(name) != checksum for name, checksum in inventory.items() if name != "session.images"):
        raise ValueError("Lab contains different application bytes")
    output.mkdir(parents=True, exist_ok=False)
    extracted = output / "extracted"
    with zipfile.ZipFile(archive) as package:
        manifest = json.loads(package.read("release-manifest.json"))
        names = package.namelist()
        if len(set(names)) != len(names) or manifest["files"] != inventory:
            raise ValueError("Duplicate ZIP entries or mismatched application inventory")
        allowed = {"app/" + name for name in inventory}
        if set(names) != allowed | {"release-manifest.json", "README.md"}:
            raise ValueError("Unexpected ZIP contents")
        for name, checksum in inventory.items():
            path = extracted / "app" / name
            if not path.resolve().is_relative_to((extracted / "app").resolve()):
                raise ValueError("File outside app directory")
            path.parent.mkdir(parents=True, exist_ok=True)
            with package.open("app/" + name) as payload, path.open("xb") as target:
                shutil.copyfileobj(payload, target)
            if digest(path) != checksum:
                raise ValueError(f"Extracted file mismatch: {name}")
    for file in ("app.json", "lab.json"):
        shutil.copyfile(stage / file, extracted / file)
    shutil.copytree(stage / "lab", extracted / "lab")
    result = regression(extracted, output / "regression", set())
    evidence = {"archiveSha256": expected_sha.lower(), "sourceCommit": manifest["sourceCommit"],
                "appManifestSha256": digest(stage / "app.json"), "labManifestSha256": digest(stage / "lab.json"),
                "status": result["status"], "cases": {k: v["bundle"] for k, v in result["tests"].items()}}
    (output / "candidate.json").write_text(json.dumps(evidence, indent=2) + "\n", encoding="utf-8")
    return result["status"] == "passed"


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("archive", type=Path)
    parser.add_argument("sha256", help="expected SHA-256 from the candidate record")
    parser.add_argument("stage", type=Path, help="matching publisher stage with its lab")
    parser.add_argument("output", type=Path, help="new directory for extraction and reports")
    args = parser.parse_args()
    raise SystemExit(0 if verify(args.archive, args.sha256, args.stage, args.output) else 1)
