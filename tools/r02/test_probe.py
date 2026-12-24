import os
from pathlib import Path
import shutil
import tempfile
import unittest
from unittest.mock import MagicMock, patch

import probe


class ProbeProfileChecks(unittest.TestCase):
    def launch(self, code):
        """Run a probe that ends with `code` and return the profile that its host was given."""
        host = MagicMock()
        host.__enter__.return_value = host
        host.poll.return_value = None
        host.wait.return_value = 0
        with (patch("subprocess.Popen", return_value=host) as start, patch("time.sleep"),
              patch("subprocess.run", return_value=MagicMock(returncode=code))):
            self.assertEqual(probe.run(Path("bundle"), "listing"), code)
        environment = start.call_args.kwargs["env"]
        self.assertNotEqual(environment["USERPROFILE"], os.environ.get("USERPROFILE"))
        profile = Path(environment["USERPROFILE"])
        self.addCleanup(shutil.rmtree, profile, ignore_errors=True)
        self.assertTrue(profile.is_relative_to(tempfile.gettempdir()))
        self.assertTrue(Path(environment["APPDATA"]).is_relative_to(profile))
        return profile

    def test_the_profile_of_the_shells_goes_after_a_pass_and_stays_after_a_failure(self):
        self.assertFalse(self.launch(0).exists())
        self.assertTrue(self.launch(1).is_dir())


if __name__ == "__main__":
    unittest.main()
