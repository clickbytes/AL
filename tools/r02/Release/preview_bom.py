"""Generate a draft CycloneDX 1.5 BOM for one locally packaged Preview ZIP."""
import argparse
import base64
import hashlib
import json
from pathlib import Path
import sys
import zipfile

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from Release.preview_package import FILES, verify_inputs
from Release.nuget_bom import describe
from publish import CORE, MAP, digest


def hashed(algorithm, value):
    return [{"alg": algorithm, "content": value}]


def packages(lock, host, cache=None, inventory=None):
    rows = {}

    def add(name, version, encoded, scope):
        raw = base64.b64decode(encoded, validate=True)
        if len(raw) != 64:
            raise ValueError(f"Expected NuGet SHA512 for {name}")
        key = (name.lower(), version)
        sha, scopes = rows.setdefault(key, (raw.hex(), set()))
        if sha != raw.hex():
            raise ValueError(f"Conflicting package hashes for {name} {version}")
        scopes.add(scope)

    for tfm, graph in lock["dependencies"].items():
        for name, info in graph.items():
            if info["type"].lower() != "project":
                add(name, info["resolved"], info["contentHash"], "Desktop lock " + tfm)
    for identity, encoded in host.items():
        if encoded:
            name, version = identity.rsplit("/", 1)
            add(name, version, encoded, "SessionHost restore")
    shipped = {Path(p).name.lower(): (p, value) for p, value in (inventory or {}).items()
               if p.lower().endswith((".dll", ".exe"))}
    components = []
    for (name, version), (sha, scopes) in sorted(rows.items()):
        props = [dict(name="AL:evidence", value=", ".join(sorted(scopes))),
                 dict(name="AL:nuget-restore-content-sha512", value=sha)]
        component = dict(type="library", name=name, version=version, properties=props)
        if cache is not None:
            archive_hash, metadata = describe(cache, name, version, sha, shipped)
            component["hashes"] = hashed("SHA-512", archive_hash)
            props.extend(metadata)
        components.append(component)
    return components


def draft(stage, candidate, cache=None):
    stage = stage.resolve(strict=True)
    with zipfile.ZipFile(candidate) as z:
        expected = {"app/" + p for p in FILES} | {"README.md", "release-manifest.json"}
        if len(z.namelist()) != len(expected) or set(z.namelist()) != expected:
            raise ValueError("Unexpected ZIP inventory")
        manifest = json.loads(z.read("release-manifest.json"))
        app = json.loads((stage / "app.json").read_bytes())
        runtime = json.loads((stage / "runtime-build.json").read_bytes())
        if (app.keys() != FILES or app != manifest["files"] or manifest["coreSha256"] != CORE or
                runtime["core"] != CORE or runtime["publisher"] != manifest["stageReportedPublisherSha256"] or
                digest(stage / "inputs.json") != manifest["sourceInventorySha256"]):
            raise ValueError("ZIP and stage provenance differ")
        verify_inputs(stage, manifest["sourceCommit"])
        components = []
        for name in sorted(expected):
            with z.open(name) as stream:
                sha = hashlib.file_digest(stream, "sha256").hexdigest()
            if name.startswith("app/") and app[name[4:]] != sha:
                raise ValueError(f"Archive differs from stage: {name}")
            components.append(dict(type="file", name=name, hashes=hashed("SHA-256", sha),
                                   description="Present in the candidate ZIP"))
        lockfile = "src/Apps/AL.Desktop/packages.lock.json"
        lock = z.read("app/licenses/packages.lock.json")
        if digest(stage / "source" / lockfile) != hashlib.sha256(lock).hexdigest():
            raise ValueError("Packaged dependency lock differs from the verified source")
        components.extend(packages(json.loads(lock), runtime["packages"], cache, app))
    module = json.loads(MAP.read_bytes())["moduleApps"]
    if digest(MAP) != runtime["projectMap"]:
        raise ValueError("Use the matching project map for the source stage")
    components.extend([
        dict(type="library", name="Devolutions.Terminal.Core", version="2027.1.0", hashes=hashed("SHA-256", CORE),
             description="Pinned managed compiler input"),
        dict(type="library", name="ModuleApps.Abstractions", version=module["commit"],
             description="Pinned source inputs compiled with AL",
             properties=[dict(name="AL:source-sha256:" + p, value=v) for p, v in sorted(module["pins"].items())]),
    ])
    return dict(bomFormat="CycloneDX", specVersion="1.5", version=1, metadata=dict(
        component=dict(type="application", name="AL's Terminal", version=manifest["packageVersion"],
                       hashes=hashed("SHA-256", digest(candidate))),
        properties=[dict(name="AL:distribution", value="Internal candidate; distribution rights pending review"),
                    dict(name="AL:sourceCommit", value=manifest["sourceCommit"]),
                    dict(name="AL:coverage", value="Files verified in archive; libraries are restore or compiler inputs. Exact post-link composition and license conclusions remain unverified.")]),
        components=components)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("stage", "candidate", "output"):
        parser.add_argument(name, type=Path)
    parser.add_argument("--nuget-cache", type=Path, help="Record downloaded archive hashes, declared licenses and matching native assets")
    args = parser.parse_args()
    data = draft(args.stage, args.candidate, args.nuget_cache)
    with args.output.open("x", encoding="utf-8", newline="\n") as out:
        json.dump(data, out, indent=2)
        out.write("\n")
