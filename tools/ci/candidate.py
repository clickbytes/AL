"""Verify the relationship between a reviewed preview ZIP and its adjacent records."""
import hashlib
import json
import re
import zipfile


IMAGES = ("AL.Desktop.exe", "AL.SessionHost.exe")


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def require(condition, reason):
    if not condition:
        raise ValueError(reason)


def file_hash(item):
    hashes = item["hashes"]
    require(len(hashes) == 1 and hashes[0]["alg"] == "SHA-256", "Invalid component hashes")
    return hashes[0]["content"]


def inventory(bom, record):
    meta = bom["metadata"]
    app = meta["component"]
    commits = [p["value"] for p in meta["properties"] if p["name"] == "AL:sourceCommit"]
    require(bom["bomFormat"] == "CycloneDX" and app["type"] == "application"
            and app["name"] == "AL's Terminal" and commits == [record["commit"]]
            and app["version"] == record["version"] and file_hash(app) == record["sha256"],
            "SBOM belongs to a different candidate")
    files = {}
    for item in bom["components"]:
        if item["type"] == "file":
            name = item["name"]
            require(name not in files, "Duplicate file in SBOM")
            files[name] = file_hash(item)
    return files


def verify(folder, record):
    version = record["version"]
    name = record["archive"]
    require(re.fullmatch(r"[0-9][0-9A-Za-z.+-]*", version) and name == f"AL-{version}-win-x64.zip",
            "Unexpected archive name")
    archive = folder / name
    expected = record["sha256"]
    listed = (folder / "SHA256SUMS").read_text(encoding="utf-8").split()
    require(listed == [expected, name] and digest(archive) == expected, "Archive digest mismatch")
    bom_bytes = (folder / "bom.cdx.json").read_bytes()
    require(hashlib.sha256(bom_bytes).hexdigest() == record["bomSha256"], "SBOM changed since delivery")
    files = inventory(json.loads(bom_bytes), record)
    with zipfile.ZipFile(archive) as package:
        names = package.namelist()
        require(len(names) == len(files) and set(names) == files.keys(), "SBOM file set mismatch")
        raw = package.read("release-manifest.json")
        require(raw == (folder / "release-manifest.json").read_bytes(), "Manifest differs from ZIP")
        manifest = json.loads(raw)
        require(manifest["sourceCommit"] == record["commit"] and manifest["packageVersion"] == version
                and manifest["runtimeIdentifier"] == "win-x64" and manifest["distribution"] == "public-preview",
                "Unexpected manifest identity")
        payload = manifest["files"]
        require(set(files) == {"README.md", "release-manifest.json"} | {"app/" + p for p in payload},
                "Manifest file set mismatch")
        for path, sha in files.items():
            with package.open(path) as stream:
                require(hashlib.file_digest(stream, "sha256").hexdigest() == sha, "SBOM file digest mismatch")
            if path.startswith("app/"):
                require(payload[path[4:]] == sha, "Manifest file digest mismatch")
        pins = package.read("app/session.images").decode("ascii").splitlines()
        require(sorted(pins) == sorted(f"{payload[p]} {p}" for p in IMAGES), "Runtime image pins mismatch")
    return manifest
