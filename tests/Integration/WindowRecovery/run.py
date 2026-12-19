"""Publish an instrumented Desktop into a private copy of an existing lab."""
import argparse
import os
from pathlib import Path
import runpy
import shutil
import subprocess
import tempfile
import uuid


ROOT = Path(__file__).resolve().parents[3]
APPS = ("AL.SessionHost", "AL.Desktop", "AL.SessionProbe", "AL.Desktop.Next")
PROJECTS = ("AL.Extensions", "AL.Discovery", "AL.Workspaces", "AL.Commands", "AL.Session.Contracts", "AL.Session.Transport", "AL.Session.Client", "AL.Desktop")
ENTRY = "                [\"--window-recovery\", var report] => WindowRecoveryProbe.Window(desktop, report),\n"
ANCHOR = "                _ => new TerminalWindow()"


def isolated_source(stage, inventory, write):
    source = stage / "source"
    for project in PROJECTS:
        shutil.copytree(ROOT / "src" / project, source / "src" / project,
                        ignore=shutil.ignore_patterns("obj", "bin", ".vs", "__pycache__", ".git"))
    write(stage / "desktop-inputs.json", inventory(source))
    project = source / "src" / "AL.Desktop"
    entry = project / "Program.cs"
    original = entry.read_text(encoding="utf-8")
    if original.count(ANCHOR) != 1:
        raise ValueError("Desktop entry point changed")
    entry.write_text(original.replace(ANCHOR, ENTRY + ANCHOR), encoding="utf-8")
    shutil.copyfile(Path(__file__).with_name("WindowRecoveryProbe.cs"), project / "WindowRecoveryProbe.cs")
    write(stage / "test-inputs.json", inventory(source))
    return project


def setup(stage, lab, helpers):
    target = stage / "lab"
    shutil.copytree(lab, target)
    project = isolated_source(stage, helpers["inventory"], helpers["write"])
    args = ["rtk", "proxy", "dotnet", "publish", str(project), "-c", "Release", "-r", "win-x64",
            "-p:PublishAot=true", "-p:RestoreLockedMode=true", "-p:Version=0.2.0", "--nologo", "-v:minimal",
            "-o", str(stage / "desktop")]
    with (stage / "publish.log").open("xb") as log:
        subprocess.run(args, cwd=stage, stdout=log, stderr=subprocess.STDOUT, timeout=360, check=True)
    shutil.copyfile(stage / "desktop" / "AL.Desktop.exe", target / "AL.Desktop.exe")
    helpers["seal"](target, APPS)
    return target


def exercise(target, report):
    env = dict(os.environ, AL_SESSION_INSTANCE=str(uuid.uuid4()))
    return subprocess.run([target / "AL.Desktop.exe", "--window-recovery", report],
                          env=env, cwd=target, timeout=150).returncode


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("lab", type=Path, help="existing lab directory from tools/r02/publish.py --tests")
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
    code = exercise(target, report)
    if report.is_file():
        print(report.read_text(encoding="utf-8"), end="")
    return code


if __name__ == "__main__":
    raise SystemExit(main())
