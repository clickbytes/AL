import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest
from unittest.mock import patch

import regression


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
