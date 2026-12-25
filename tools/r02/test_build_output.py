import ctypes
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

from Release.build_output import SERIAL_MSBUILD_ARGS, PublishError, _attempt, run_publish
from Release.process_tree import ProcessTree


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

    @unittest.skipUnless(os.name == "nt", "Windows job")
    def test_the_time_limit_ends_every_process_of_the_build(self):
        # A build whose direct process still runs, and one that has ended and left a compiler behind.
        for name, after in (("waiting", "time.sleep(60)"), ("ended", "")):
            with self.subTest(name), tempfile.TemporaryDirectory() as temporary:
                root = Path(temporary)
                pid = root / "child.pid"
                parent = ("import pathlib, subprocess, sys, time\n"
                          "child = subprocess.Popen([sys.executable, '-c', 'import time; time.sleep(60)'])\n"
                          f"pathlib.Path({str(pid)!r}).write_text(str(child.pid))\n{after}")
                # Long enough for both processes to start while the CI builds beside this test.
                with self.assertRaisesRegex(PublishError, "timed out"):
                    _attempt([sys.executable, "-c", parent], root, name, root / "build.log", timeout=20)
                self.assertTrue(ended(int(pid.read_text())), "a child of the build still runs")

    def test_a_command_that_ended_at_once_keeps_its_exit_code(self):
        process = subprocess.Popen([sys.executable, "-c", "raise SystemExit(3)"])
        process.wait()
        tree = ProcessTree(process)
        tree.end()
        tree.close()
        self.assertEqual(process.returncode, 3)


def ended(pid):
    """Wait for the process with this ID. Ends it when it outlives the wait, so no test leaves one behind."""
    kernel = ctypes.WinDLL("kernel32", use_last_error=True)
    kernel.OpenProcess.restype = ctypes.c_void_p
    handle = kernel.OpenProcess(0x00100001, False, pid)  # SYNCHRONIZE | PROCESS_TERMINATE
    if not handle:
        return True
    try:
        if kernel.WaitForSingleObject(ctypes.c_void_p(handle), 10000) == 0:
            return True
        kernel.TerminateProcess(ctypes.c_void_p(handle), 1)
        return False
    finally:
        kernel.CloseHandle(ctypes.c_void_p(handle))


if __name__ == "__main__":
    unittest.main()
