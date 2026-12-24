"""One installed host at a time: which previous host may end, and what stops an update."""
import ctypes
from ctypes import wintypes
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import time
import unittest
from unittest.mock import patch

from Installation.owner import default_owner, folder_key, owner_mutex
from Installation.replacement import Refused, approve_end, end_approved, previous_hosts, remove_previous
from Maintenance.processes import Process, end_process, running_processes
import session_runtime

ROOT = Path(r"C:\checkout\artifacts\session-runtime")


def host(folder="old", pid=10, started=100, root=ROOT):
    return Process(pid, 1, str(root / folder / "AL.SessionHost.exe"), started)


def child(name, pid, parent=10, folder="old", started=200):
    return Process(pid, parent, str(ROOT / folder / name), started)


class Machine:
    """The processes of a moment, the question and what was ended."""

    def __init__(self, *processes, answer=False, owned=True):
        self.processes, self.answer, self.owned = list(processes), answer, owned
        self.asked, self.ended = [], []

    def update(self, current="new", confirm=None, end=None, listing=None):
        look = dict(processes=listing or (lambda: list(self.processes)), default_owner=lambda folder: self.owned)
        hosts = approve_end(ROOT, current, confirm=confirm or self.confirm, **look)
        end_approved(hosts, ROOT, current, end=end or self.end, **look)

    def confirm(self, terminals):
        self.asked.append(terminals)
        return self.answer

    def end(self, process):
        self.ended.append(process.pid)
        self.processes.remove(process)
        return True


class DecisionChecks(unittest.TestCase):
    def test_the_current_host_stays(self):
        machine = Machine(host("new"), child("x64/OpenConsole.exe", 11, folder="new"))
        machine.update()
        self.assertEqual((machine.asked, machine.ended), ([], []))

    def test_no_host(self):
        machine = Machine()
        machine.update()
        self.assertEqual((machine.asked, machine.ended), ([], []))

    def test_an_idle_host_ends_without_a_question(self):
        machine = Machine(host(), child("conhost.exe", 11))
        machine.update()
        self.assertEqual((machine.asked, machine.ended), ([], [10]))

    def test_terminals_end_after_yes(self):
        machine = Machine(host(), child("x64/OpenConsole.exe", 11), child("x64/OpenConsole.exe", 12),
                          child("pwsh.exe", 13), child("conhost.exe", 14), answer=True)
        machine.update()
        self.assertEqual((machine.asked, machine.ended), ([2], [10]))

    def test_no_keeps_everything(self):
        machine = Machine(host(), child("x64/OpenConsole.exe", 11))
        with self.assertRaisesRegex(Refused, "1 terminal still runs.*Nothing was changed"):
            machine.update()
        self.assertEqual(machine.ended, [])

    def test_no_console_is_no(self):
        for stdin in (None, open(os.devnull)):
            with patch("sys.stdin", stdin), patch("sys.stderr"):
                self.assertFalse(session_runtime.ask(1))
            if stdin:
                stdin.close()

    def test_open_windows_stop_the_update_before_the_question(self):
        machine = Machine(host(), child("AL.Desktop.0123.exe", 11), answer=True)
        with self.assertRaisesRegex(Refused, "Close them"):
            machine.update()
        self.assertEqual((machine.asked, machine.ended), ([], []))

    def test_a_host_that_exits_meanwhile(self):
        machine = Machine(host(), child("x64/OpenConsole.exe", 11))

        def confirm(terminals):
            machine.processes.clear()
            return True

        machine.update(confirm=confirm)
        self.assertEqual(machine.ended, [])

    def test_a_reused_id_and_a_new_terminal_are_not_ended(self):
        for later in ([host(started=999)], [host(), child("x64/OpenConsole.exe", 11),
                                             child("x64/OpenConsole.exe", 12)]):
            with self.subTest(later=len(later)):
                machine = Machine(host(), child("x64/OpenConsole.exe", 11))

                def confirm(terminals, machine=machine, later=later):
                    machine.processes = list(later)
                    return True

                with self.assertRaisesRegex(Refused, "used again"):
                    machine.update(confirm=confirm)
                self.assertEqual(machine.ended, [])

    def test_a_host_that_refuses_to_be_the_same_stops_the_update(self):
        with self.assertRaisesRegex(Refused, "used again"):
            Machine(host()).update(end=lambda process: False)

    def test_a_window_that_opens_after_the_answer_keeps_its_host(self):
        machine = Machine(host(), host("older", pid=20), answer=True)

        def end(process):
            machine.processes.append(child("AL.Desktop.0123.exe", 21, parent=20, folder="older"))
            return machine.end(process)

        with self.assertRaisesRegex(Refused, "still runs. Another previous host has already ended"):
            machine.update(end=end)
        self.assertEqual(machine.ended, [10])

    def test_the_folder_key_is_the_one_of_the_host(self):
        self.assertEqual(folder_key("C:\\Stra\u00dfe\\\u0142\u0131\\al"), "92EF2EE7C74B8274E59B28CE")

    def test_other_checkouts_debug_stages_and_test_instances_are_not_touched(self):
        other = host(root=Path(r"C:\other\artifacts\session-runtime"))
        stage = Process(21, 1, str(ROOT.parent / "run-debug-1" / "app" / "AL.SessionHost.exe"), 1)
        self.assertEqual(previous_hosts([other, stage], ROOT, "new", lambda folder: True), [])
        self.assertEqual(previous_hosts([host()], ROOT, "new", lambda folder: False), [])
        with self.assertRaisesRegex(Refused, "test instance"):
            previous_hosts([host(), host(pid=11)], ROOT, "new", lambda folder: True)


@unittest.skipUnless(os.name == "nt", "Win32 runtime")
class ProcessChecks(unittest.TestCase):
    """Real processes, all started here from a temporary folder."""

    def setUp(self):
        self.base = Path(tempfile.mkdtemp(prefix="AL-replace-")).resolve()
        self.root = self.base / "session-runtime"
        self.folder = self.root / "old"
        (self.folder / "x64").mkdir(parents=True)
        system = Path(os.environ["SystemRoot"]) / "System32"
        shutil.copyfile(system / "cmd.exe", self.folder / "AL.SessionHost.exe")
        shutil.copyfile(system / "PING.EXE", self.folder / "x64" / "OpenConsole.exe")
        (self.folder / "session.runtime").write_text("old", encoding="ascii")
        self.started = []

    def tearDown(self):
        for process in running_processes():
            if Path(process.path).is_relative_to(self.base):
                end_process(process)
        for process in self.started:
            process.wait(timeout=30)
        failed = self._outcome.result.failures or self._outcome.result.errors
        if any(test is self for test, _ in failed):
            print("Kept for inspection:", self.base)
        else:
            # A console may still hold its file for a moment after its process has ended.
            shutil.rmtree(self.base, onexc=lambda remove, path, error: (time.sleep(1), remove(path)))

    def start_host(self):
        """A stand-in host with one console under it, as a host has for a terminal."""
        process = subprocess.Popen(
            [self.folder / "AL.SessionHost.exe", "/d", "/c", r"x64\OpenConsole.exe -n 120 127.0.0.1 >nul"],
            cwd=self.folder, creationflags=subprocess.CREATE_NO_WINDOW)
        self.started.append(process)
        deadline = time.monotonic() + 60
        while not any(entry.parent == process.pid and entry.path.lower().endswith("openconsole.exe")
                      for entry in running_processes()):
            self.assertLess(time.monotonic(), deadline, "the console did not start")
        return process

    def own_mutex(self):
        kernel = ctypes.WinDLL("kernel32", use_last_error=True)
        kernel.CreateMutexW.restype = wintypes.HANDLE
        kernel.CreateMutexW.argtypes = (ctypes.c_void_p, wintypes.BOOL, wintypes.LPCWSTR)
        kernel.CloseHandle.argtypes = (wintypes.HANDLE,)
        handle = kernel.CreateMutexW(None, False, owner_mutex(self.folder))
        self.assertTrue(handle)
        self.addCleanup(kernel.CloseHandle, handle)

    def test_only_the_process_that_was_listed_ends(self):
        running = self.start_host()
        entry = next(item for item in running_processes() if item.pid == running.pid)
        self.assertFalse(end_process(Process(entry.pid, entry.parent, entry.path, entry.started - 10_000_000)))
        self.assertIsNone(running.poll())
        self.assertTrue(end_process(entry))
        running.wait(timeout=30)
        self.assertTrue(end_process(entry))

    def test_a_host_with_a_terminal_ends_after_yes_and_its_folder_goes(self):
        self.assertFalse(default_owner(self.folder))
        self.own_mutex()
        self.assertTrue(default_owner(self.folder))
        running = self.start_host()
        asked = []

        def update(answer):
            look = dict(processes=running_processes, default_owner=default_owner)
            hosts = approve_end(self.root, "new", confirm=lambda terminals: asked.append(terminals) or answer, **look)
            end_approved(hosts, self.root, "new", end=end_process, **look)

        desktop = self.folder / "AL.Desktop.0123.exe"
        desktop.write_text("previous")
        with self.assertRaises(Refused) as refusal:
            update(False)
        self.assertIn(str(desktop), str(refusal.exception))
        self.assertIsNone(running.poll())
        self.assertEqual(remove_previous(self.root, "new", settle=0), [self.folder])
        update(True)
        running.wait(timeout=30)
        self.assertEqual(asked, [1, 1])
        # The stand-in has no job object, so its console is ended here.
        for process in running_processes():
            if Path(process.path).is_relative_to(self.base):
                end_process(process)
        self.assertEqual(remove_previous(self.root, "new"), [])
        self.assertFalse(self.folder.exists())


if __name__ == "__main__":
    unittest.main()
