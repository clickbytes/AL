"""Publish an instrumented Desktop into a private copy of an existing lab."""
import argparse
from contextlib import contextmanager
import ctypes
import os
from pathlib import Path
import runpy
import shutil
import statistics
import subprocess
import tempfile
import time
import uuid
from xml.etree import ElementTree


ROOT = Path(__file__).resolve().parents[3]
APPS = ("AL.SessionHost", "AL.Desktop", "AL.SessionProbe", "AL.Desktop.Next")
ENTRY = ('                ["--window-recovery", var report] => WindowRecoveryProbe.Window(desktop, report),\n'
         '                ["--screens", var report] => WindowRecoveryProbe.Window(desktop, report, WindowRecoveryProbe.OpenScreensAsync),\n'
         '                ["--resurrection", var report, var step] => WindowRecoveryProbe.Resurrect(desktop, report, step),\n')
ANCHOR = "                _ => new TerminalWindow()"
KEEP = "AL_KEEP_TEST_TEMP"
HEAVY = ("lab", "desktop", "source", "profile", "build")  # Keep the reports, logs and input manifests.


def referenced_projects(project):
    """The folders of `project` and of everything it references, so that no list can fall behind the project files."""
    waiting, folders = [project], set()
    while waiting:
        current = waiting.pop().resolve()
        if current.parent not in folders:
            folders.add(current.parent)
            includes = (item.get("Include") for item in ElementTree.parse(current).iter("ProjectReference"))
            # ModuleApps is referenced through a property and copied with the shared inputs.
            waiting += [current.parent / include for include in includes if not include.startswith("$(")]
    return sorted(folders)


def isolated_source(stage, helpers):
    source = stage / "source"
    inventory, write = helpers["inventory"], helpers["write"]
    for path in helpers["SHARED"]:
        (source / path).parent.mkdir(parents=True, exist_ok=True)
        original = ROOT / path
        if path.startswith("artifacts/dsModuleApps/") and os.environ.get("ModuleAppsRoot"):
            original = Path(os.environ["ModuleAppsRoot"]) / Path(path).relative_to("artifacts/dsModuleApps")
        shutil.copyfile(original, source / path)
    for folder in referenced_projects(ROOT / helpers["PROJECTS"]["AL.Desktop"].file):
        shutil.copytree(folder, source / folder.relative_to(ROOT),
                        ignore=shutil.ignore_patterns("obj", "bin", ".vs", "__pycache__", ".git"))
    write(stage / "desktop-inputs.json", inventory(source))
    project = source / helpers["PROJECTS"]["AL.Desktop"].path
    entry = project / "Program.cs"
    original = entry.read_text(encoding="utf-8")
    if original.count(ANCHOR) != 1:
        raise ValueError("Desktop entry point changed")
    entry.write_text(original.replace(ANCHOR, ENTRY + ANCHOR), encoding="utf-8")
    for probe in ("WindowRecoveryProbe.cs", "ResurrectionProbe.cs", "ScreenOpeningProbe.cs"):
        shutil.copyfile(Path(__file__).with_name(probe), project / probe)
    write(stage / "test-inputs.json", inventory(source))
    return project


def setup(stage, lab, helpers):
    target = stage / "lab"
    shutil.copytree(lab, target)
    project = isolated_source(stage, helpers)
    args = ["rtk", "proxy", "dotnet", "publish", str(project), "-c", "Release", "-r", "win-x64",
            "-p:PublishAot=true", "-p:RestoreLockedMode=true", "--nologo", "-v:minimal",
            "--artifacts-path", str(stage / "build"), "-o", str(stage / "desktop")]
    with (stage / "publish.log").open("xb") as log:
        env = dict(os.environ, AVALONIA_TELEMETRY_OPTOUT="1")
        if os.environ.get("ModuleAppsRoot"):
            env["MODULEAPPSROOT"] = str(stage / "source" / "artifacts" / "dsModuleApps")
        subprocess.run(args, cwd=stage / "source", env=env,
                       stdout=log, stderr=subprocess.STDOUT, timeout=360, check=True)
    shutil.copyfile(stage / "desktop" / "AL.Desktop.exe", target / "AL.Desktop.exe")
    helpers["seal"](target, APPS)
    return target


def isolated_environment(report, profile_name=None):
    # The host inherits this environment, and PSReadLine keeps the history of its shells under these folders.
    profile = report.parent / "profile"
    if profile_name:
        profile /= profile_name
    roaming = profile / "AppData" / "Roaming"
    local = profile / "AppData" / "Local"
    roaming.mkdir(parents=True, exist_ok=True)
    local.mkdir(parents=True, exist_ok=True)
    return dict(os.environ, AL_SESSION_INSTANCE=str(uuid.uuid4()), USERPROFILE=str(profile), APPDATA=str(roaming),
                LOCALAPPDATA=str(local), TEMP=str(profile), TMP=str(profile))


def exercise(target, report):
    env = isolated_environment(report)
    return subprocess.run([target / "AL.Desktop.exe", "--window-recovery", report],
                          env=env, cwd=target, timeout=150).returncode


def screens(target, report, repetitions):
    """Measure separate real Desktop launches. Exclude the first, which warms the machine's file cache."""
    from Release.process_tree import ProcessTree
    geometry = None
    samples = []
    with report.open("x", encoding="utf-8") as results:
        for index in range(repetitions + 1):
            output = report.with_name(f"screens-{index}.txt")
            env = isolated_environment(output, profile_name=f"screens-{index}")
            env["PROMPT"] = "$P$G"
            with subprocess.Popen([target / "AL.Desktop.exe", "--screens", output], env=env, cwd=target) as process:
                children = ProcessTree(process)
                try:
                    code = process.wait(timeout=150)
                    wait_for_images(target)
                    if code:
                        raise RuntimeError(f"Screen probe exited with {code}. See {output}")
                except BaseException:
                    children.end()
                    raise
                finally:
                    children.close()
            lines = output.read_text(encoding="utf-8").splitlines()
            if len(lines) != 2 or not lines[0].startswith("READY screens=12 ") or lines[1] != "PASS empty_host":
                raise ValueError(f"Incomplete measurement: {output}")
            sample = dict(field.split("=", 1) for field in lines[0].split()[1:])
            setting = tuple(sample[k] for k in ("shell", "width", "height", "scale"))
            if geometry is not None and setting != geometry:
                raise ValueError(f"Screen settings changed from {geometry} to {setting}: {output}")
            geometry = setting
            print("warmup" if not index else f"run={index}", lines[0], "host_exited", file=results, flush=True)
            if index:
                samples.append(sample)
        for key in ("elapsed_us", "desktop_private", "host_private", "desktop_growth", "host_growth",
                    "desktop_ws", "host_ws"):
            values = [int(sample[key]) for sample in samples]
            print(key, f"median={statistics.median(values)} min={min(values)} max={max(values)}", file=results)
    return 0


@contextmanager
def cleanup_after(cleanup):
    """Keep the original probe error if cleanup also fails."""
    try:
        yield
    except BaseException as failure:
        try:
            cleanup()
        except Exception as secondary:
            failure.add_note(f"Cleanup also failed: {secondary!r}")
        raise
    else:
        cleanup()


def resurrect(target, report):
    """Every subprocess is a fresh Desktop with the same private session host."""
    env = isolated_environment(report)

    def launch(step):
        subprocess.run([target / "AL.Desktop.exe", "--resurrection", report, step],
                       env=env, cwd=target, timeout=60, check=True)

    with cleanup_after(lambda: launch("cleanup")):
        identity, tick, epoch = None, 0, 0
        for step in ["start", *(["resume"] * 19), "finish"]:
            launch(step)
            result = report.read_text(encoding="utf-8").splitlines()[-1].split()
            if len(result) != 8 or result[0] != "PASS" or (identity and result[1:6] != identity):
                raise ValueError(f"Process identity changed: {result}")
            if int(result[6]) <= epoch or int(result[7]) <= tick:
                raise ValueError(f"Lease or counter did not advance: {result}")
            identity, epoch, tick = result[1:6], int(result[6]), int(result[7])
        return 0


def _check_image(path):
    """Probe an existing image for exclusive access without changing its contents."""
    api = ctypes.WinDLL("kernel32", use_last_error=True)
    api.CreateFileW.restype = ctypes.c_void_p
    handle = api.CreateFileW(str(path), 0x40000000, 0, None, 3, 0, None)  # GENERIC_WRITE, OPEN_EXISTING
    if handle == ctypes.c_void_p(-1).value:
        raise ctypes.WinError(ctypes.get_last_error())
    api.CloseHandle(ctypes.c_void_p(handle))


def wait_for_images(lab, timeout=20):
    deadline = time.monotonic() + timeout
    for name in ("AL.SessionHost.exe", "AL.Desktop.exe", "TerminalFixture.exe", "x64/OpenConsole.exe"):
        image = lab / name
        if not image.resolve().is_relative_to(lab):
            raise ValueError(f"Image outside the private lab: {image}")
        while image.exists():
            try:
                _check_image(image)
                break
            except OSError as error:
                if time.monotonic() >= deadline:
                    raise TimeoutError(f"Kept stage {lab.parent}. Image still unavailable: {image}") from error
                time.sleep(0.25)


def discard_build(stage, remove_tree):
    """A passing run needs only its evidence. Failures keep the whole stage for diagnosis."""
    stage = stage.resolve(strict=True)
    paths = [stage / name for name in HEAVY]
    if any(path.resolve() != path for path in paths):
        raise ValueError(f"Unexpected directory redirection in {stage}")
    if os.name == "nt":
        wait_for_images(stage / "lab")
    for path in paths:
        if not remove_tree(path):
            raise RuntimeError(f"Could not remove {path}. Reports retained at {stage}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("lab", type=Path, help="existing lab directory from tools/r02/publish.py --tests")
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--resurrect", action="store_true", help="20 abrupt Desktop exits with a live fixture")
    mode.add_argument("--screens", type=int, metavar="N", help="one warm-up and N runs opening 12 live CMD screens")
    arguments = parser.parse_args()
    if arguments.screens is not None and arguments.screens < 3:
        parser.error("--screens requires at least three measured runs")
    helpers = runpy.run_path(str(ROOT / "tools" / "r02" / "publish.py"))
    stage = Path(tempfile.mkdtemp(prefix="AL-WR-"))
    print("stage", stage, flush=True)
    target = setup(stage, arguments.lab.resolve(strict=True), helpers)
    names = ("AL.Desktop.exe", "AL.SessionHost.exe", "TerminalFixture.exe", "session.images")
    for name in names:
        print(helpers["digest"](target / name), name)
        if name in ("AL.SessionHost.exe", "TerminalFixture.exe"):
            if helpers["digest"](target / name) != helpers["digest"](arguments.lab / name):
                raise ValueError("copied image changed")
    report = stage / "result.txt"
    try:
        if arguments.screens:
            code = screens(target, report, arguments.screens)
        else:
            code = (resurrect if arguments.resurrect else exercise)(target, report)
    finally:
        if report.is_file():
            print(report.read_text(encoding="utf-8"), end="")
    if code == 0 and report.is_file() and not os.environ.get(KEEP):
        discard_build(stage, helpers["remove_tree"])
    return code


if __name__ == "__main__":
    raise SystemExit(main())
