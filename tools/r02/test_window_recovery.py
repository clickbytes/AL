from pathlib import Path
import runpy
import tempfile
import unittest
from unittest.mock import patch
from xml.etree import ElementTree

ROOT = Path(__file__).resolve().parents[2]
SCENARIO = runpy.run_path(str(ROOT / "tests/Integration/WindowRecovery/run.py"))


class WindowRecoveryChecks(unittest.TestCase):
    def test_the_isolated_copy_has_every_referenced_project(self):
        # The pinned ModuleApps files are a build input that a checkout without them cannot copy.
        helpers = dict(runpy.run_path(str(ROOT / "tools/r02/publish.py")), SHARED=())
        with tempfile.TemporaryDirectory() as temporary:
            stage = Path(temporary).resolve()
            desktop = SCENARIO["isolated_source"](stage, helpers)
            missing = [f"{project.stem} -> {include}"
                       for project in (stage / "source").rglob("*.csproj")
                       for include in (item.get("Include")
                                       for item in ElementTree.parse(project).iter("ProjectReference"))
                       if not include.startswith("$(") and not (project.parent / include).is_file()]
            self.assertTrue((desktop / "AL.Desktop.csproj").is_file())
            self.assertEqual(missing, [])

    def test_the_shells_of_the_scenario_get_a_temporary_profile(self):
        with tempfile.TemporaryDirectory() as temporary:
            stage = Path(temporary)
            with patch("subprocess.run") as run:
                SCENARIO["exercise"](stage / "lab", stage / "result.txt")
            environment = run.call_args.kwargs["env"]
            for name in ("USERPROFILE", "APPDATA"):
                self.assertTrue(Path(environment[name]).is_relative_to(stage), name)
                self.assertTrue(Path(environment[name]).is_dir(), name)


if __name__ == "__main__":
    unittest.main()
