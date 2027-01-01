"""Use the existing WindowRecovery instrumentation in an isolated Native AOT lab."""

import importlib.util
import os
from pathlib import Path
import shutil
import subprocess

import publish
from regression import verify_bundle


_RUNNER = publish.ROOT / "tests" / "Integration" / "WindowRecovery" / "run.py"
_SPEC = importlib.util.spec_from_file_location("window_recovery", _RUNNER)
recovery = importlib.util.module_from_spec(_SPEC)
_SPEC.loader.exec_module(recovery)


def build(stage, lab):
    lab = lab.resolve(strict=True)
    if lab.name != "lab":
        raise ValueError("Expected the lab directory of a published tests stage")
    verify_bundle(lab.parent, "lab")
    target = stage / "lab"
    shutil.copytree(lab, target)
    shutil.copyfile(lab.parent / "lab.json", stage / "lab.json")
    verify_bundle(stage, "lab")

    project = recovery.isolated_source(stage, vars(publish))
    entry = project / "Program.cs"
    instrument = ('                ["--soak", var path, var step, var seconds, var count] => '
                  'WindowRecoveryProbe.Soak(desktop, path, step, int.Parse(seconds), int.Parse(count)),\n')
    original = entry.read_text(encoding="utf-8")
    entry.write_text(original.replace(recovery.ANCHOR, instrument + recovery.ANCHOR), encoding="utf-8")
    return publish_instrumented(stage, project)


def publish_instrumented(stage, project):
    shutil.copyfile(Path(__file__).with_name("soak") / "SoakProbe.cs", project / "SoakProbe.cs")
    publish.write(stage / "soak-inputs.json", publish.inventory(stage / "source"))
    command = ["rtk", "proxy", "dotnet", "publish", str(project), "-c", "Release", "-r", "win-x64",
               "-p:PublishAot=true", "-p:RestoreLockedMode=true", "--nologo", "-v:minimal",
               "--artifacts-path", str(stage / "build"), "-o", str(stage / "desktop")]
    with (stage / "publish.log").open("xb") as log:
        subprocess.run(command, cwd=stage / "source", env=dict(os.environ, AVALONIA_TELEMETRY_OPTOUT="1"),
                       stdout=log, stderr=subprocess.STDOUT, timeout=1200, check=True)
    return seal(stage)


def seal(stage):
    target = stage / "lab"
    (stage / "lab.json").rename(stage / "published-lab.json")
    shutil.copyfile(stage / "desktop" / "AL.Desktop.exe", target / "AL.Desktop.exe")
    publish.seal(target, recovery.APPS)
    verify_bundle(stage, "lab")
    return target


def discard(stage):
    """Keep manifests, metrics and logs, remove only successful private build files."""
    recovery.discard_build(stage, publish.remove_tree)
