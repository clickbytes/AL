"""The work that is compared. Each scenario prepares a folder and a command for every run."""
import io
import json
from pathlib import Path
import subprocess
import tarfile
from typing import Callable, NamedTuple

PROJECT = "src/Apps/AL.SessionHost/AL.SessionHost.csproj"
REPOSITORY_FILES = 20_000
OUTPUT_BYTES = 100_000_000
NPM_PACKAGES, NPM_FILES = 40, 25


class Context(NamedTuple):
    root: Path  # The checkout whose session host the build scenario builds.
    folder: Path  # The fresh folder of this comparison.
    build_options: list  # Options of `dotnet build`, without the artifacts path.
    repository: Path = None  # A large repository of the caller, instead of the generated one.


class Scenario(NamedTuple):
    name: str
    title: str
    program: str  # Must be on PATH.
    prepare: Callable  # (context, count) returns `count` pairs of a folder and a command.


def dotnet_build(context, count):
    """A build without incremental state: every run gets a fresh artifacts folder."""
    options = subprocess.list2cmdline(context.build_options)
    return [(context.root, f'dotnet build "{context.root / PROJECT}" --artifacts-path '
                           f'"{context.folder / "dotnet" / str(number)}" {options}') for number in range(count)]


def git_status(context, count):
    repository = context.repository or make_repository(context.folder / "repository", REPOSITORY_FILES)
    return [(repository, "git -c safe.directory=* status")] * count


def output(context, count):
    folder = context.folder / "output"
    make_output(folder / "big.txt", OUTPUT_BYTES)
    return [(folder, "type big.txt")] * count


def npm_install(context, count):
    """Every run installs into an empty project. Only the cache is shared, and the warm-up runs fill it."""
    folder = context.folder / "npm"
    manifest = make_packages(folder / "tarballs", NPM_PACKAGES, NPM_FILES)
    (folder / "npmrc").write_text("", encoding="utf-8")
    steps = []
    for number in range(count):
        project = folder / str(number)
        project.mkdir()
        (project / "package.json").write_text(manifest, encoding="utf-8")
        steps.append((project, "npm install --offline --no-audit --no-fund --no-update-notifier "
                               r"--cache ..\cache --userconfig ..\npmrc"))
    return steps


def make_repository(folder, count):
    """A committed tree of small files with a few changes, so that the status has something to report."""
    files = [folder / f"d{number // 100:03}" / f"f{number:05}.txt" for number in range(count)]
    for number, file in enumerate(files):
        file.parent.mkdir(parents=True, exist_ok=True)
        file.write_text(f"file {number}\n", encoding="utf-8")
    git = ["git", "-c", "safe.directory=*", "-c", "core.autocrlf=false", "-c", "core.fsmonitor=false",
           "-c", "core.hooksPath=", "-c", "commit.gpgsign=false", "-c", "user.name=bench",
           "-c", "user.email=bench@example.invalid", "-C", str(folder)]
    for arguments in (["init", "-q"], ["add", "-A"], ["commit", "-q", "-m", "files"]):
        subprocess.run(git + arguments, check=True, stdin=subprocess.DEVNULL, capture_output=True)
    for number, file in enumerate(files[::max(1, count // 10)]):
        file.write_text("changed\n", encoding="utf-8")
        (file.parent / f"new{number}.txt").write_text("new\n", encoding="utf-8")
    return folder


def make_output(file, size):
    """Write at least `size` bytes of numbered lines of 100 bytes, which fit the width of the terminal."""
    file.parent.mkdir(parents=True, exist_ok=True)
    filler = "abcdefghij" * 9
    block = "".join(f"{number:07} {filler}\r\n" for number in range(10_000)).encode()
    with file.open("wb") as stream:
        for _ in range(-(-size // len(block))):
            stream.write(block)


def make_packages(folder, count, files):
    """Write local packages as tarballs and return the manifest of a project that depends on all of them."""
    folder.mkdir(parents=True, exist_ok=True)
    dependencies = {}
    for package in range(count):
        name = f"bench-package-{package:02}"
        with tarfile.open(folder / f"{name}.tgz", "w:gz") as archive:
            contents = {"package.json": json.dumps({"name": name, "version": "1.0.0"})}
            contents.update({f"lib/m{number:02}.js": f"module.exports = {number};\n" * 20 for number in range(files)})
            for path, text in contents.items():
                data = text.encode()
                entry = tarfile.TarInfo(f"package/{path}")
                entry.size = len(data)
                archive.addfile(entry, io.BytesIO(data))
        dependencies[name] = f"file:../tarballs/{name}.tgz"
    return json.dumps({"name": "bench", "version": "1.0.0", "private": True, "dependencies": dependencies}, indent=2)


SCENARIOS = (
    Scenario("dotnet-build", "dotnet build of AL.SessionHost", "dotnet", dotnet_build),
    Scenario("git-status", f"git status, {REPOSITORY_FILES} files", "git", git_status),
    Scenario("output", f"{OUTPUT_BYTES // 1_000_000} MB of output", "cmd", output),
    Scenario("npm-install", f"npm install, {NPM_PACKAGES} local packages", "npm", npm_install),
)
