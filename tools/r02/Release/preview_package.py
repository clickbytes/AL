"""Package a local Windows Preview candidate from a sealed R02 Release stage."""
import argparse
import hashlib
import io
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import zipfile

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from publish import CORE, ROOT, digest
from regression import verify_bundle
from Release.build_contract import VERSION
from Release.projects import MODULE_PINS, SHARED, source_directories
from Release.sources import check_path


FILES = {
    "AL.Desktop.exe", "AL.SessionHost.exe", "conpty.dll", "x64/OpenConsole.exe", "session.images",
    "av_libglesv2.dll", "e_sqlite3.dll", "libHarfBuzzSharp.dll", "libSkiaSharp.dll",
    "licenses/AL.txt",
    "licenses/ANGLE/LICENSE", "licenses/Apache-2.0.txt", "licenses/Desktop.md", "licenses/dotnet-LICENSE.txt",
    "licenses/dotnet-ThirdPartyNotices.txt", "licenses/HarfBuzzSharp/LICENSE.txt",
    "licenses/HarfBuzzSharp/THIRD-PARTY-NOTICES.txt", "licenses/MIT.txt",
    "licenses/packages.lock.json", "licenses/SkiaSharp/LICENSE.txt",
    "licenses/SkiaSharp/THIRD-PARTY-NOTICES.txt", "licenses/SQLite/LICENSE.txt",
}
QUICKSTART = b"""# AL's Terminal for Windows x64

Preview. The programs are not signed.
Extract the entire ZIP into a new directory and open app/AL.Desktop.exe.
Keep app/ intact. Create a terminal, then close and reopen the window to
reconnect while its host is running. A Windows restart ends live processes.
Extract a newer candidate side by side. Keep the previous directory while
its host is running. To remove an unused copy, close its sessions and app,
then delete that extracted directory. User data is stored separately.
AL is under the MIT license, see app/licenses/AL.txt. The notices of the
bundled third-party components are beside it.
"""


def verify_inputs(stage, commit):
    """Match the complete declared source closure with Git, allowing Windows checkout line endings."""
    if not re.fullmatch(r"[a-f0-9]{40}", commit):
        raise ValueError("Supply the full source commit")
    inputs = json.loads((stage / "inputs.json").read_bytes())
    paths = [p for p in SHARED if p not in MODULE_PINS] + source_directories((stage / "lab.json").is_file())
    result = subprocess.run(["git", "archive", "--format=zip", commit, "--", *paths],
                            cwd=ROOT, capture_output=True, check=True)
    with zipfile.ZipFile(io.BytesIO(result.stdout)) as source:
        tracked = {f.filename for f in source.infolist() if not f.is_dir()}
        if tracked | MODULE_PINS.keys() != inputs.keys():
            raise ValueError("Source inventory differs from the commit")
        for path in tracked:
            data = (stage / "source" / path).read_bytes()
            blob = source.read(path)
            if hashlib.sha256(data).hexdigest() != inputs[path] or (
                data != blob and (b"\x00" in blob or data.replace(b"\r\n", b"\n") != blob.replace(b"\r\n", b"\n"))
            ):
                raise ValueError(f"Source input differs from commit: {path}")
        if any(inputs.get(p) != pin or digest(stage / "source" / p) != pin for p, pin in MODULE_PINS.items()):
            raise ValueError("ModuleApps inputs differ from pins")


def image_versions(bundle):
    script = """
    $ErrorActionPreference = 'Stop'
    $result = @{}
    foreach ($name in 'AL.Desktop.exe','AL.SessionHost.exe') {
        $info = (Get-Item -LiteralPath (Join-Path $env:AL_PACKAGE_INPUT $name)).VersionInfo
        if (!$info.FileVersion -or !$info.ProductVersion) { throw "Missing version for $name" }
        $result[$name] = @{fileVersion=$info.FileVersion; productVersion=$info.ProductVersion}
    }
    $result | ConvertTo-Json -Compress
    """
    result = subprocess.run(["powershell.exe", "-NoProfile", "-NonInteractive", "-Command", script],
                            env=dict(os.environ, AL_PACKAGE_INPUT=str(bundle)), capture_output=True, check=True)
    return json.loads(result.stdout)


def package(stage, output, commit):
    if not re.fullmatch(r"[0-9]+\.[0-9]+\.[0-9]+-(?:preview|rc)\.[1-9][0-9]*", VERSION):
        raise ValueError("Unsupported candidate version")
    stage, output = stage.resolve(strict=True), output.resolve()
    if output.exists() or output.is_relative_to(stage):
        raise ValueError("Choose a new output directory outside the stage")
    bundle = stage / "app"
    check_path(bundle)
    dirs = {parent.as_posix() for file in FILES for parent in Path(file).parents}
    for folder, children, names in os.walk(bundle):
        for name in children + names:
            path = Path(folder) / name
            check_path(path)
            if path.relative_to(bundle).as_posix() not in (dirs if name in children else FILES):
                raise ValueError(f"App entry outside Preview file list: {name}")
    verify_bundle(stage, "app")
    inventory = json.loads((stage / "app.json").read_bytes())
    if inventory.keys() != FILES:
        raise ValueError("App files differ from the approved Preview file list")
    runtime = json.loads((stage / "runtime-build.json").read_bytes())
    if (runtime["rid"], runtime["configuration"], runtime["nativeAot"], runtime["core"]) != (
        "win-x64", "Release", True, CORE
    ):
        raise ValueError("Expected a pinned Release win-x64 Native AOT stage")
    verify_inputs(stage, commit)
    images = image_versions(bundle)
    if any(image["productVersion"] != VERSION for image in images.values()):
        raise ValueError(f"The programs do not carry version {VERSION}: {images}")
    manifest = json.dumps(dict(packageVersion=VERSION, sourceCommit=commit, distribution="public-preview",
        runtimeIdentifier="win-x64", sourceInventorySha256=digest(stage / "inputs.json"),
        stageReportedPublisherSha256=runtime["publisher"], sdk=runtime["sdk"], coreSha256=CORE,
        imageVersions=images,
        files=inventory), indent=2, sort_keys=True).encode() + b"\n"
    output.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=output.parent) as temp:
        folder = Path(temp) / "delivery"
        folder.mkdir()
        archive = folder / f"AL-{VERSION}-win-x64.zip"
        with zipfile.ZipFile(archive, "x") as z:
            def write(name, data):
                entry = zipfile.ZipInfo(name)
                entry.create_system = 3
                entry.external_attr = 0o100644 << 16
                z.writestr(entry, data, compress_type=zipfile.ZIP_DEFLATED, compresslevel=6)
            for name in sorted(inventory):
                path = stage / "app" / name
                for parent in path.relative_to(stage).parents:
                    check_path(stage / parent)
                check_path(path)
                data = path.read_bytes()
                if hashlib.sha256(data).hexdigest() != inventory[name]:
                    raise ValueError(f"App changed during packaging: {name}")
                write("app/" + name, data)
            write("README.md", QUICKSTART)
            write("release-manifest.json", manifest)
        (folder / "release-manifest.json").write_bytes(manifest)
        (folder / "SHA256SUMS").write_bytes(f"{digest(archive)}  {archive.name}\n".encode())
        folder.rename(output)
    return output / archive.name


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("stage", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--source-commit", required=True)
    args = parser.parse_args()
    print(package(args.stage, args.output, args.source_commit))
