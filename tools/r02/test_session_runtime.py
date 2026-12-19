import os
from pathlib import Path
import tempfile
import unittest

from publish import CORE, check_overlap, digest, inventory
from session_runtime import DESKTOP, HOST, fingerprint, install


class RuntimeChecks(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.base = Path(temporary.name)
        self.root = self.base / "runtime"
        self.build = dict(configuration="Release", sdk="10", core=CORE, packages={"compiler": "v1"})
        self.inputs = {"src/AL.SessionHost/Program.cs": "stable", "src/AL.Desktop/Program.cs": "changed"}

    def stage(self, version):
        stage = self.base / version
        bundle = stage / "app"
        (bundle / "x64").mkdir(parents=True)
        (bundle / "licenses").mkdir()
        for path, data in [(DESKTOP, version), (HOST, "host-" + version), ("conpty.dll", "pty"),
                           ("x64/OpenConsole.exe", "backend")]:
            (bundle / path).write_text(data)
        return stage, (self.inputs, inventory(bundle), self.build)

    def test_compatibility(self):
        _, (inputs, manifest, build) = self.stage("first")
        key = fingerprint(inputs, manifest, build)[0]
        self.assertEqual(key, fingerprint(dict(inputs, **{"src/AL.Desktop/Program.cs": "other"}), manifest, build)[0])
        for path in ["src/AL.Session.Contracts/Wire.cs", "src/AL.SessionHost/Program.cs",
                     "src/AL.Session.Client/SessionClient.cs", "src/AL.Terminal/TerminalSession.cs"]:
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
