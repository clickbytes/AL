"""Build the session host and the runner, and put them into one folder as the host requires."""
import hashlib
from pathlib import Path
import shutil
import subprocess

from measure import HOST, RUNNER

HOST_PROJECT = "src/Apps/AL.SessionHost/AL.SessionHost.csproj"
RUNNER_PROJECT = "tools/bench/Runner/AL.Bench.csproj"


def main_checkout(root):
    """The checkout that holds the untracked inputs of a worktree."""
    common = subprocess.run(["git", "-c", "safe.directory=*", "-C", str(root), "rev-parse", "--path-format=absolute",
                             "--git-common-dir"], check=True, capture_output=True, text=True).stdout.strip()
    return Path(common).parent


def find_modules(checkouts, given=None):
    """Return the ModuleApps checkout: the given folder, or the one under artifacts of a checkout."""
    for folder in [given] if given else [checkout / "artifacts/dsModuleApps" for checkout in checkouts]:
        if (folder / "platform/Abstractions/Abstractions.csproj").is_file():
            return folder.resolve()
    raise RuntimeError("ModuleApps was not found. Pass --modules, see docs/guides/build.md.")


def find_core(checkouts, pin, given=None):
    """Return the pinned terminal core: the given file, or one under artifacts of a checkout."""
    found = [given] if given else [file for checkout in checkouts
                                   for file in sorted(checkout.glob("artifacts/*/Devolutions.Terminal.Core.dll"))]
    for file in found:
        if file.is_file() and hashlib.sha256(file.read_bytes()).hexdigest() == pin:
            return file.resolve()
    raise RuntimeError("The pinned Devolutions.Terminal.Core.dll was not found. Pass --core.")


def build_options(modules, core):
    """Options of every `dotnet build` here. No build server outlives a build, and none asks the network."""
    return ["--disable-build-servers", "--nologo", "-v:q", "-p:NuGetAudit=false",
            f"-p:ModuleAppsRoot={modules.as_posix()}", f"-p:CorePath={core.as_posix()}"]


def build(root, project, artifacts, options, environment, log, extra=()):
    with open(log, "wb") as stream:
        done = subprocess.run(["dotnet", "build", str(root / project), "-c", "Release", "--artifacts-path",
                               str(artifacts), *extra, *options], cwd=root, env=environment,
                              stdin=subprocess.DEVNULL, stdout=stream, stderr=subprocess.STDOUT)
    if done.returncode != 0:
        raise RuntimeError(f"The build of {project} failed. See {log}")


def build_host(root, folder, options, environment):
    # With a runtime identifier the ConPTY files lie beside the program, where the host looks for them.
    build(root, HOST_PROJECT, folder / "host-build", options, environment, folder / "host-build.log",
          ["-r", "win-x64", "--self-contained", "false"])
    return folder / "host-build/bin/AL.SessionHost/release_win-x64"


def build_runner(root, folder, options, environment):
    build(root, RUNNER_PROJECT, folder / "runner-build", options, environment, folder / "runner-build.log")
    return folder / "runner-build/bin/AL.Bench/release"


def assemble(bundle, host, runner):
    """Copy the host and then the runner into `bundle` and name both programs in session.images."""
    if not (host / HOST).is_file():
        raise RuntimeError(f"No {HOST} in {host}")
    shutil.copytree(host, bundle, ignore=shutil.ignore_patterns("session.*", "*.pdb"))
    for source in sorted(runner.rglob("*")):
        target = bundle / source.relative_to(runner)
        # A file that both have is one of the shared libraries. The one of the host stays.
        if source.is_file() and not target.exists():
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(source, target)
    pins = "".join(f"{hashlib.sha256((bundle / name).read_bytes()).hexdigest()} {name}\n" for name in (HOST, RUNNER))
    (bundle / "session.images").write_text(pins, encoding="utf-8")
    return bundle
