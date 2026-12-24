import hashlib
import json
import os
from pathlib import Path
import shutil
import tempfile
import unittest
from unittest.mock import patch
from zipfile import ZipFile

from Release import preview_package as preview


class PreviewPackageTests(unittest.TestCase):
    def setUp(self):
        self.root = Path(tempfile.mkdtemp(prefix="al-preview-package-"))
        self.stage = self.root / "stage"
        self.app = self.stage / "app"
        for name in preview.FILES:
            path = self.app / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(name.encode())
        peers = ("AL.Desktop.exe", "AL.SessionHost.exe")
        (self.app / "session.images").write_text("".join(f"{preview.digest(self.app / p)} {p}\n" for p in peers))
        self.inventory()
        (self.stage / "inputs.json").write_text("{}")
        (self.stage / "runtime-build.json").write_text(json.dumps(dict(rid="win-x64", configuration="Release",
            nativeAot=True, core=preview.CORE, sdk="fixture", publisher="fixture")))
        (self.stage / "lab").mkdir()
        (self.stage / "lab/TerminalFixture.exe").write_bytes(b"fixture")

    def tearDown(self):
        result = self._outcome.result
        if any(test == self for test, _ in result.errors + result.failures):
            print(f"Retained failed fixture at {self.root}")
        else:
            shutil.rmtree(self.root)

    def inventory(self):
        files = {f.relative_to(self.app).as_posix(): preview.digest(f) for f in self.app.rglob("*") if f.is_file()}
        (self.stage / "app.json").write_text(json.dumps(files))

    def build(self, output, host=preview.VERSION):
        images = {"AL.Desktop.exe": {"productVersion": preview.VERSION}, "AL.SessionHost.exe": {"productVersion": host}}
        with patch.object(preview, "verify_inputs") as verifier, \
                patch.object(preview, "image_versions", return_value=images):
            result = preview.package(self.stage, self.root / output, "f" * 40)
            verifier.assert_called_once_with(self.stage, "f" * 40)
            return result

    def test_only_app_and_documents_and_reproducible_across_timestamps(self):
        first = self.build("first")
        os.utime(self.app / "conpty.dll", (1000000000, 1000000000))
        second = self.build("second")
        self.assertEqual(preview.digest(first), preview.digest(second))
        with ZipFile(first) as archive:
            self.assertEqual(set(archive.namelist()), {"README.md", "release-manifest.json"} |
                             {"app/" + n for n in preview.FILES})
            manifest = archive.read("release-manifest.json")
            self.assertEqual(manifest, (first.parent / "release-manifest.json").read_bytes())
            for name, pin in json.loads(manifest)["files"].items():
                self.assertEqual(hashlib.sha256(archive.read("app/" + name)).hexdigest(), pin)
        self.assertEqual((first.parent / "SHA256SUMS").read_text().split()[0], preview.digest(first))

    def test_a_program_with_another_version_is_not_packaged(self):
        with self.assertRaisesRegex(ValueError, "do not carry version"):
            self.build("bad", host="0.2.0")
        self.assertFalse((self.root / "bad").exists())

    def test_unlisted_change_and_resealed_fixture_rejected(self):
        (self.app / "conpty.dll").write_bytes(b"changed")
        with self.assertRaisesRegex(ValueError, "inventory mismatch"):
            self.build("bad")
        (self.app / "TerminalFixture.exe").write_bytes(b"fixture")
        self.inventory()
        with self.assertRaisesRegex(ValueError, "file list"):
            self.build("bad")
        self.assertFalse((self.root / "bad").exists())
