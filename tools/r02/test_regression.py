from contextlib import contextmanager
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest
from unittest.mock import patch
from uuid import UUID

import regression
from publish import seal


@contextmanager
def trial():
    root = Path(tempfile.mkdtemp(prefix="al-probe-routing-")).resolve()
    try:
        yield root
    except Exception:
        print(f"Failed routing check retained at {root}")
        raise
    else:
        shutil.rmtree(root)


class ProbeRoutingChecks(unittest.TestCase):
    def test_even_a_sealed_session_probe_belongs_only_in_the_lab(self):
        with trial() as stage:
            for name in ("app", "lab"):
                bundle = stage / name
                (bundle / "x64").mkdir(parents=True)
                for file in ("AL.SessionHost.exe", "AL.Desktop.exe", "AL.SessionProbe.exe", "TerminalFixture.exe",
                             "conpty.dll", "x64/OpenConsole.exe"):
                    (bundle / file).write_text(file, encoding="utf-8")
                seal(bundle, ["AL.SessionHost", "AL.Desktop", "AL.SessionProbe"])
            with self.assertRaisesRegex(ValueError, "only in the lab"):
                regression.verify_bundle(stage, "app")
            self.assertEqual(regression.verify_bundle(stage, "lab")["status"], "passed")

    def test_only_the_two_fixture_scenarios_use_the_lab_client(self):
        expected = {
            "self-test": ("app", "AL.Desktop.exe"),
            "probe": ("app", "AL.Desktop.exe"),
            "preview": ("lab", "AL.Desktop.exe"),
            "vim-probe": ("lab", "AL.Desktop.exe"),
            "snapshot-probe": ("lab", "AL.Desktop.exe"),
            "cli-probe": ("lab", "AL.SessionProbe.exe"),
            "extension-probe": ("lab", "AL.SessionProbe.exe"),
        }
        self.assertEqual(expected.keys(), regression.CASES.keys())
        instances = set()
        flag = "AL_ENABLE_EXPERIMENTAL_EXTENSIONS"
        with trial() as root:
            stage = root / "stage"
            with patch.dict(os.environ, {flag: "1"}), patch("regression.subprocess.run") as run, \
                    patch("regression.verify_report") as verify:
                run.return_value.returncode = 0
                for mode, (bundle, executable) in expected.items():
                    result = regression.run_case(stage, root, mode)
                    self.assertEqual(result["status"], "passed", mode)
                    self.assertEqual(result["executable"], executable)
                    report = root / result["expected_report"]
                    self.assertEqual(run.call_args.args[0], [stage / bundle / executable, f"--{mode}", report])
                    self.assertEqual(run.call_args.kwargs["cwd"], stage / bundle)
                    env = run.call_args.kwargs["env"]
                    instances.add(UUID(env["AL_SESSION_INSTANCE"]))
                    self.assertEqual(env.get(flag), "1" if mode == "extension-probe" else None)
                    verify.assert_called_with(mode, report)
                self.assertEqual(len(instances), len(expected))


@unittest.skipUnless(os.name == "nt", "Windows processes")
class TimeLimitChecks(unittest.TestCase):
    def host(self, folder):
        """A process that stays, with its image in `folder`."""
        folder.mkdir(parents=True, exist_ok=True)
        image = folder / "AL.SessionHost.exe"
        shutil.copyfile(Path(os.environ["SystemRoot"]) / "System32" / "PING.EXE", image)
        process = subprocess.Popen([image, "-n", "60", "127.0.0.1"], stdout=subprocess.DEVNULL, cwd=folder.anchor)
        self.addCleanup(lambda: (process.kill(), process.wait()))
        return process

    def test_a_probe_over_its_limit_leaves_no_program_of_its_stage(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        base = Path(temporary.name).resolve()
        stage, output = base / "stage", base / "output"
        output.mkdir()
        inside = self.host(stage / "app")
        # A folder whose name only begins like the stage is another one.
        outside = self.host(base / "stage-other" / "app")
        real = subprocess.run

        def run(args, **options):
            if str(args[0]).endswith(regression.DESKTOP):
                raise subprocess.TimeoutExpired(args, options["timeout"])
            return real(args, **options)

        with patch("subprocess.run", side_effect=run):
            result = regression.run_case(stage, output, "self-test")
        self.assertEqual((result["status"], result["reason"]), ("failed", "Timed out after 30 seconds"))
        inside.wait(timeout=10)
        self.assertIsNone(outside.poll())


if __name__ == "__main__":
    unittest.main()
