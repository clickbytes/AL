"""Build the three R00 probes from a fresh source copy."""
from hashlib import sha256
from pathlib import Path
import platform
import shutil
import subprocess

PIN = "287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e"
ROOT = Path(__file__).resolve().parents[2]


def digest(path):
    return sha256(path.read_bytes()).hexdigest()


def contracts_head(contracts):
    def git(*args):
        return subprocess.check_output(["git", "-C", contracts, *args], text=True, timeout=30).strip()

    if git("rev-parse", "HEAD") != PIN or git("status", "--porcelain", "--untracked-files=all"):
        raise ValueError(f"A clean ModuleApps checkout at {PIN} is required")
    if not (contracts / "platform/Abstractions/Abstractions.csproj").is_file():
        raise ValueError("Missing Abstractions project")
    return PIN


def copy_inputs(directory):
    manifest = {}
    for project in ("AL.AotProbe", "AL.PtyProbe", "AL.IpcProbe"):
        source = ROOT / "spikes" / project
        target = directory / project
        target.mkdir(parents=True)
        for file in sorted(source.iterdir()):
            if file.suffix in {".cs", ".csproj", ".py"}:
                path = target / file.name
                shutil.copyfile(file, path)
                manifest[path.relative_to(directory).as_posix()] = digest(path)
    return manifest


def publish(directory, contracts, log):
    contracts = contracts.resolve(strict=True)
    metadata = dict(platform=platform.platform(), moduleApps=contracts_head(contracts),
                    sdk=subprocess.check_output(["dotnet", "--version"], text=True).strip(),
                    sources=copy_inputs(directory / "src"), executables={})
    programs = {}
    for name, project in (("managed", "AL.AotProbe"), ("aot", "AL.AotProbe"),
                          ("pty", "AL.PtyProbe"), ("ipc", "AL.IpcProbe")):
        args = ["dotnet", "publish", directory / "src" / project, "-c", "Release", "-r", "win-x64",
                "--self-contained", str(name == "aot").lower(), "--artifacts-path", directory / name]
        if project == "AL.AotProbe":
            args.extend([f"-p:PublishAot={str(name == 'aot').lower()}", f"-p:ModuleAppsRoot={contracts}"])
        with (log / f"publish-{name}.log").open("xb") as stream:
            subprocess.run(args, cwd=directory, stdout=stream, stderr=subprocess.STDOUT,
                           check=True, timeout=300)
        program = directory / name / "publish" / project / "release_win-x64" / (project + ".exe")
        programs[name] = program
        metadata["executables"][name] = digest(program)
        if name != "aot":
            metadata["executables"][name + ".dll"] = digest(program.with_suffix(".dll"))
    contracts_head(contracts)
    return metadata, programs
