"""Publish an instrumented Desktop into a private copy of an existing lab."""
import argparse
import os
from pathlib import Path
import runpy
import shutil
import subprocess
import tempfile
import uuid
from xml.etree import ElementTree


ROOT = Path(__file__).resolve().parents[3]
APPS = ("AL.SessionHost", "AL.Desktop", "AL.SessionProbe", "AL.Desktop.Next")
ENTRY = ('                ["--window-recovery", var report] => WindowRecoveryProbe.Window(desktop, report),\n'
         '                ["--resurrection", var report, var step] => WindowRecoveryProbe.Resurrect(desktop, report, step),\n')
ANCHOR = "                _ => new TerminalWindow()"
KEEP = "AL_KEEP_TEST_TEMP"
HEAVY = ("lab", "desktop", "source", "profile")  # About 0.5 GiB. The report, publish log and input manifests stay.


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
        shutil.copyfile(ROOT / path, source / path)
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
    for probe in ("WindowRecoveryProbe.cs", "ResurrectionProbe.cs"):
        shutil.copyfile(Path(__file__).with_name(probe), project / probe)
    write(stage / "test-inputs.json", inventory(source))
    return project


def setup(stage, lab, helpers):
    target = stage / "lab"
    shutil.copytree(lab, target)
    project = isolated_source(stage, helpers)
    args = ["rtk", "proxy", "dotnet", "publish", str(project), "-c", "Release", "-r", "win-x64",
            "-p:PublishAot=true", "-p:RestoreLockedMode=true", "--nologo", "-v:minimal",
            "-o", str(stage / "desktop")]
    with (stage / "publish.log").open("xb") as log:
        subprocess.run(args, cwd=stage / "source", env=dict(os.environ, AVALONIA_TELEMETRY_OPTOUT="1"),
                       stdout=log, stderr=subprocess.STDOUT, timeout=360, check=True)
    shutil.copyfile(stage / "desktop" / "AL.Desktop.exe", target / "AL.Desktop.exe")
    helpers["seal"](target, APPS)
    return target


def isolated_environment(report):
    # The host inherits this environment, and PSReadLine keeps the history of its shells under these folders.
    profile = report.parent / "profile"
    roaming = profile / "AppData" / "Roaming"
    roaming.mkdir(parents=True, exist_ok=True)
    return dict(os.environ, AL_SESSION_INSTANCE=str(uuid.uuid4()), USERPROFILE=str(profile), APPDATA=str(roaming),
                TEMP=str(profile), TMP=str(profile))


def exercise(target, report):
    env = isolated_environment(report)
    return subprocess.run([target / "AL.Desktop.exe", "--window-recovery", report],
                          env=env, cwd=target, timeout=150).returncode


def resurrect(target, report):
    """Every subprocess is a fresh Desktop with the same private session host."""
    env = isolated_environment(report)

    def launch(step):
        subprocess.run([target / "AL.Desktop.exe", "--resurrection", report, step],
                       env=env, cwd=target, timeout=60, check=True)

    try:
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
    finally:
        launch("cleanup")


def discard_build(stage, remove_tree):
    """A passing run needs only its evidence. Failures keep the whole stage for diagnosis."""
    for name in HEAVY:
        if not remove_tree(stage / name):
            print(f"warning: could not remove {stage / name}", flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("lab", type=Path, help="existing lab directory from tools/r02/publish.py --tests")
    parser.add_argument("--resurrect", action="store_true", help="20 abrupt Desktop exits with a live fixture")
    arguments = parser.parse_args()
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
        code = (resurrect if arguments.resurrect else exercise)(target, report)
    finally:
        if report.is_file():
            print(report.read_text(encoding="utf-8"), end="")
    if code == 0 and report.is_file() and not os.environ.get(KEEP):
        discard_build(stage, helpers["remove_tree"])
    return code


if __name__ == "__main__":
    raise SystemExit(main())
