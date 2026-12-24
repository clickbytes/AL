import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest

from Maintenance.processes import RunningImages


class RunningImageChecks(unittest.TestCase):
    def test_a_folder_with_polish_letters_is_in_use(self):
        folder = Path(tempfile.mkdtemp(prefix="AL-zażółć-Łódź-"))
        image = folder / "waiting.exe"
        shutil.copy(Path(os.environ["SystemRoot"]) / "System32" / "cmd.exe", image)
        # It waits for input until it is killed.
        with subprocess.Popen([image, "/d", "/q", "/k"], cwd=folder, stdin=subprocess.PIPE,
                              stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
                              creationflags=subprocess.CREATE_NO_WINDOW) as process:
            try:
                used = RunningImages().using(folder)
            finally:
                process.kill()
        self.assertTrue(used, f"not reported as in use: {folder}")
        shutil.rmtree(folder)


if __name__ == "__main__":
    unittest.main()
