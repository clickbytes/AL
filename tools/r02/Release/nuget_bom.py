"""Describe exact NuGet archives from the restore cache used by the build."""
import base64
import hashlib
import json
from pathlib import Path
import xml.etree.ElementTree as ET
import zipfile


def describe(cache, name, version, lock_hash, shipped):
    root = cache.resolve(strict=True)
    folder = (root / name / version).resolve(strict=True)
    if not folder.is_relative_to(root):
        raise ValueError(f"Package outside restore cache: {name}")
    path = folder / f"{name}.{version}.nupkg"
    restored = json.loads((folder / ".nupkg.metadata").read_bytes())["contentHash"]
    if base64.b64decode(restored, validate=True).hex() != lock_hash:
        raise ValueError(f"Restore metadata differs from lock: {name}")
    with path.open("rb") as stream:
        archive_hash = hashlib.file_digest(stream, "sha512").digest()
    if base64.b64decode((folder / (path.name + ".sha512")).read_text().strip(), validate=True) != archive_hash:
        raise ValueError(f"Archive differs from download checksum: {name}")
    properties = []
    with zipfile.ZipFile(path) as archive:
        spec, = [n for n in archive.namelist() if "/" not in n and n.lower().endswith(".nuspec")]
        metadata = ET.fromstring(archive.read(spec)).find("{*}metadata")
        if metadata is None or metadata.findtext("{*}id", "").lower() != name:
            raise ValueError(f"Archive package identity mismatch: {name}")
        license_node = metadata.find("{*}license")
        if license_node is not None and license_node.text:
            properties.append({"name": "AL:nuspec-license-" + license_node.get("type", "value"),
                               "value": license_node.text.strip()})
        else:
            url = metadata.findtext("{*}licenseUrl")
            if url:
                properties.append({"name": "AL:nuspec-license-url", "value": url.strip()})
        for entry in archive.namelist():
            filename = Path(entry).name.lower()
            if filename not in shipped:
                continue
            with archive.open(entry) as stream:
                sha = hashlib.file_digest(stream, "sha256").hexdigest()
            target, expected = shipped[filename]
            if sha == expected:
                properties.append({"name": "AL:verbatim-native-asset", "value": f"{entry} -> app/{target}"})
    return archive_hash.hex(), properties
