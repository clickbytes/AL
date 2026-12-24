import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest

from Maintenance.processes import Process
from publish import CORE, ROOT, check_overlap, digest, inventory
from Release.projects import GUI, HOST as HOST_PROJECT, PROJECTS
from session_runtime import DESKTOP, HOST, fingerprint, install, update


class ReportedPathChecks(unittest.TestCase):
    def test_both_powershells_read_the_reported_path(self):
        with tempfile.TemporaryDirectory(prefix="AL-zażółć-Łódź-é-") as folder:
            # As in run.ps1: capture the output and read it as JSON. The folder travels in the environment.
            script = ("$answer = & $env:AL_TEST_PYTHON -B -c 'import os, session_runtime; "
                      "session_runtime.report(os.environ[''AL_TEST_FOLDER''])'; "
                      "if ($LASTEXITCODE) { exit 1 }; Test-Path -LiteralPath ($answer | ConvertFrom-Json)")
            env = dict(os.environ, AL_TEST_PYTHON=sys.executable, AL_TEST_FOLDER=folder,
                       PYTHONPATH=str(Path(__file__).parent))
            for shell in ("powershell.exe", "pwsh.exe"):
                with self.subTest(shell):
                    done = subprocess.run([shell, "-NoProfile", "-NonInteractive", "-Command", script], env=env,
                                          capture_output=True, timeout=60)
                    self.assertEqual((done.returncode, done.stdout.strip()), (0, b"True"), done.stderr)


class RuntimeChecks(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.base = Path(temporary.name)
        self.root = self.base / "runtime"
        self.build = dict(configuration="Release", sdk="10", core=CORE, packages={"compiler": "v1"})
        self.host_source = PROJECTS[HOST_PROJECT].path + "/Program.cs"
        self.desktop_source = PROJECTS[GUI].path + "/Program.cs"
        self.inputs = {self.host_source: "stable", self.desktop_source: "changed"}
        self.projects = [project.file for project in PROJECTS.values() if project.role in ("host", "protocol")]
        self.inputs.update((path, digest(ROOT / path)) for path in self.projects)

    def stage(self, version):
        stage = self.base / version
        bundle = stage / "app"
        (bundle / "x64").mkdir(parents=True)
        (bundle / "licenses").mkdir()
        for path, data in [(DESKTOP, version), (HOST, "host-" + version), ("conpty.dll", "pty"),
                           ("x64/OpenConsole.exe", "backend")]:
            (bundle / path).write_text(data)
        for path in self.projects:
            (stage / "source" / path).parent.mkdir(parents=True)
            shutil.copyfile(ROOT / path, stage / "source" / path)
        return stage, (self.inputs, inventory(bundle), self.build)

    def test_fingerprint(self):
        _, (inputs, manifest, build) = self.stage("first")
        key = fingerprint(inputs, manifest, build)[0]
        self.assertEqual(key, fingerprint(dict(inputs, **{self.desktop_source: "other"}), manifest, build)[0])
        for path in [PROJECTS["AL.Session.Contracts"].path + "/Wire.cs", self.host_source,
                     PROJECTS["AL.Session.Client"].path + "/SessionClient.cs",
                     PROJECTS["AL.Terminal"].path + "/TerminalSession.cs"]:
            self.assertNotEqual(key, fingerprint(dict(inputs, **{path: "other"}), manifest, build)[0])
        self.assertNotEqual(key, fingerprint(inputs, dict(manifest, **{"conpty.dll": "other"}), build)[0])
        self.assertNotEqual(key, fingerprint(inputs, manifest, dict(build, sdk="other"))[0])

    def test_conflicting_native_sidecars(self):
        first, _ = self.stage("first")
        next_stage, _ = self.stage("second")
        check_overlap(first / "app/x64", next_stage / "app/x64")
        with self.assertRaises(ValueError):
            check_overlap(first / "app", next_stage / "app")

    @unittest.skipUnless(os.name == "nt", "Win32 runtime")
    def test_registration_and_host_pins(self):
        first, initial = self.stage("first")
        second, update = self.stage("second")
        a = install(first, self.root, initial)
        b = install(second, self.root, update)
        self.assertNotEqual(a, b)
        self.assertEqual(a.parent, b.parent)
        self.assertEqual(digest(a.parent / HOST), initial[1][HOST])
        self.assertEqual(install(first, self.root, initial), a)
        self.assertEqual(len((a.parent / "session.clients").read_text().splitlines()), 2)
        (a.parent / HOST).write_text("different")
        with self.assertRaises(ValueError):
            install(second, self.root, update)

    @unittest.skipUnless(os.name == "nt", "Win32 runtime")
    def test_an_update_leaves_one_installed_host(self):
        first, initial = self.stage("first")
        second, changed = self.stage("second")
        (second / "app" / "conpty.dll").write_text("other pty")
        changed = (changed[0], inventory(second / "app"), changed[2])
        options = dict(processes=lambda: [], owner=lambda folder: True)
        old = update(first, self.root, initial, **options).parent
        kept = update(second, self.root, changed, replace=False, **options).parent
        self.assertTrue(old.is_dir() and kept.is_dir())
        self.assertEqual(update(first, self.root, initial, **options).parent, old)
        self.assertEqual(sorted(path.name for path in self.root.iterdir()), [".install.lock", old.name])

    @unittest.skipUnless(os.name == "nt", "Win32 runtime")
    def test_a_failed_installation_ends_no_host(self):
        first, initial = self.stage("first")
        second, changed = self.stage("second")
        options = dict(processes=lambda: [Process(10, 1, str(old / HOST), 1)] if old else [],
                       owner=lambda folder: True, end=lambda process: self.fail("the host was ended"))
        old = None
        old = update(first, self.root, initial, **options).parent
        (second / "app" / "conpty.dll").write_text("other pty")
        changed = (changed[0], inventory(second / "app"), changed[2])
        (second / "app" / "conpty.dll").write_text("changed later")
        with self.assertRaises(ValueError):
            update(second, self.root, changed, **options)
        self.assertTrue((old / HOST).is_file())

    @unittest.skipUnless(os.name == "nt", "Win32 runtime")
    def test_invalid_registration_and_changed_source(self):
        first, initial = self.stage("first")
        second, update = self.stage("second")
        a = install(first, self.root, initial)
        roster = a.parent / "session.clients"
        before = roster.read_bytes()
        (second / "app" / DESKTOP).write_text("changed after validation")
        with self.assertRaises(ValueError):
            install(second, self.root, update)
        self.assertEqual(before, roster.read_bytes())
        roster.write_text("invalid")
        with self.assertRaises(ValueError):
            install(first, self.root, initial)

    @unittest.skipUnless(os.name == "nt", "Win32 runtime")
    def test_a_half_removed_host_is_replaced(self):
        first, initial = self.stage("first")
        installed = install(first, self.root, initial).parent
        for gone in (HOST, "session.images", "x64/OpenConsole.exe"):
            with self.subTest(gone):
                (installed / gone).unlink()
                self.assertEqual(install(first, self.root, initial).parent, installed)
                self.assertEqual(digest(installed / HOST), initial[1][HOST])
                self.assertTrue((installed / gone).is_file())
                self.assertEqual(list(self.root.glob(".removed-*")), [])

    @unittest.skipUnless(os.name == "nt", "Win32 runtime")
    def test_a_damaged_host_that_runs_is_not_touched(self):
        first, initial = self.stage("first")
        installed = install(first, self.root, initial).parent
        (installed / "conpty.dll").unlink()
        before = sorted(path.name for path in installed.iterdir())
        program = installed / "running.exe"
        shutil.copyfile(Path(os.environ["SystemRoot"]) / "System32" / "PING.EXE", program)
        process = subprocess.Popen([program, "-n", "60", "127.0.0.1"], stdout=subprocess.DEVNULL, cwd=self.base)
        try:
            with self.assertRaisesRegex(ValueError, "in use"):
                install(first, self.root, initial)
            self.assertEqual(sorted(path.name for path in installed.iterdir()), sorted(before + [program.name]))
        finally:
            process.kill()
            process.wait()

    @unittest.skipUnless(os.name == "nt", "Win32 runtime")
    def test_a_repeated_registration_marks_the_host_as_used(self):
        first, initial = self.stage("first")
        roster = install(first, self.root, initial).parent / "session.clients"
        os.utime(roster, (0, 0))
        install(first, self.root, initial)
        self.assertGreater(roster.stat().st_mtime, 0)
