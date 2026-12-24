import os
from pathlib import Path
import shutil
import string
import subprocess
import unittest

from scratch import folder

SCRIPT = Path(__file__).resolve().parents[2] / "ci.ps1"


@unittest.skipUnless(os.name == "nt" and shutil.which("pwsh"), "ci.ps1 needs PowerShell 7 on Windows")
class CiScriptTests(unittest.TestCase):
    def test_a_relative_core_is_taken_from_the_folder_of_the_caller(self):
        caller = folder(self)
        # A drive that does not exist stops the script before it creates anything.
        drive = next(letter for letter in reversed(string.ascii_uppercase) if not os.path.exists(letter + ":\\"))
        done = subprocess.run(["pwsh", "-NoProfile", "-File", str(SCRIPT), "-Core", r"none\core.dll",
                               "-Root", drive + r":\ci"], cwd=caller, capture_output=True, timeout=120)
        output = done.stdout.decode("utf-8", "replace")
        self.assertEqual(done.returncode, 1, output)
        self.assertIn(os.path.normcase(caller / "none" / "core.dll"), os.path.normcase(output))


if __name__ == "__main__":
    unittest.main()
