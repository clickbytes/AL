from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

from Release.build_output import SERIAL_MSBUILD_ARGS, run_publish


class BuildOutputChecks(unittest.TestCase):
    def test_opt_in_disables_servers_and_serializes_msbuild_once(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            calls = []

            def attempt(args, source, label, path):
                calls.append(args)
                return 0, False

            with patch("Release.build_output._attempt", side_effect=attempt):
                run_publish(["dotnet", "publish", "AL.SessionHost"], root, root, "host",
                            disable_build_servers=True)

            expected = ["dotnet", "publish", "AL.SessionHost", *SERIAL_MSBUILD_ARGS]
            self.assertEqual(calls, [expected])

    def test_task_host_retry_adds_serial_options_once(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            calls = []

            def attempt(args, source, label, path):
                calls.append(args)
                path.write_text("first attempt" if len(calls) == 1 else "retry", encoding="utf-8")
                return (1, True) if len(calls) == 1 else (0, False)

            with patch("Release.build_output._attempt", side_effect=attempt):
                run_publish(["dotnet", "publish", "AL.SessionHost"], root, root, "host",
                            retry_task_host=True)

            base = ["dotnet", "publish", "AL.SessionHost"]
            self.assertEqual(calls, [base, [*base, *SERIAL_MSBUILD_ARGS]])
            self.assertEqual((root / "host.first.log").read_text(encoding="utf-8"), "first attempt")

    def test_opt_in_task_host_retry_repeats_same_serial_command(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            calls = []

            def attempt(args, source, label, path):
                calls.append(args)
                path.write_text("first attempt" if len(calls) == 1 else "retry", encoding="utf-8")
                return (1, True) if len(calls) == 1 else (0, False)

            with patch("Release.build_output._attempt", side_effect=attempt):
                run_publish(["dotnet", "publish", "AL.SessionHost"], root, root, "host",
                            retry_task_host=True, disable_build_servers=True)

            expected = ["dotnet", "publish", "AL.SessionHost", *SERIAL_MSBUILD_ARGS]
            self.assertEqual(calls, [expected, expected])


if __name__ == "__main__":
    unittest.main()
