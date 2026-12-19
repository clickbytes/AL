"""Shared isolation for one managed Desktop experiment at a time."""
from pathlib import Path
import os
import shutil
import subprocess
import tempfile
import uuid

REPO = Path(__file__).resolve().parents[3]
SOURCES = ("AL.Commands", "AL.Desktop", "AL.Extensions", "AL.Session.Client",
           "AL.Session.Transport", "AL.Session.Contracts", "AL.Discovery", "AL.Workspaces")
HEADLESS = Path("tests/Integration/DesktopDpi/DesktopDpi.csproj")
CONSOLE = Path("tests/Unit/AL.Desktop.Tests/AL.Desktop.Tests.csproj")


class Trial:
    def __init__(self, scenario, project=HEADLESS, system_temp=False):
        work = REPO / "artifacts"
        work.mkdir(exist_ok=True)
        name = scenario.parent.name.lower()
        self.root = Path(tempfile.mkdtemp(prefix=f"{name}-research-", dir=work))
        profile = Path(tempfile.mkdtemp(prefix=f"AL-{name}-test-")) if system_temp else self.root
        self.env = dict(os.environ, AL_SESSION_INSTANCE=uuid.uuid4().hex, TEMP=str(profile), TMP=str(profile))
        self.project = project
        for source in SOURCES:
            shutil.copytree(REPO / "src" / source, self.root / "src" / source,
                            ignore=shutil.ignore_patterns("obj", "bin", ".vs"))
        folder = self.root / project.parent
        folder.mkdir(parents=True)
        shutil.copyfile(REPO / project, self.root / project)
        shutil.copyfile(scenario, folder / "Program.cs")

    def run(self):
        subprocess.run(["rtk", "proxy", "dotnet", "run", "--project", str(self.project), "-c", "Release"],
                       cwd=self.root, env=self.env, check=True, timeout=180)
