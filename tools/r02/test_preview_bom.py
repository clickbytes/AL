import base64
import hashlib
import json
from pathlib import Path
import tempfile
import unittest
import zipfile

from Release.preview_bom import packages


class PreviewBomTests(unittest.TestCase):
    def setUp(self):
        self.hash = base64.b64encode(bytes(64)).decode()
        self.lock = {"dependencies": {"net10.0": {
            "Internal": {"type": "Project"},
            "Sample": {"type": "Transitive", "resolved": "2.0", "contentHash": self.hash},
        }}}

    def test_merge_shared_inputs_and_omit_internal_project_entries(self):
        result = packages(self.lock, {"Sample/2.0": self.hash, "Internal/1.0": ""})
        self.assertEqual(len(result), 1)
        self.assertNotIn("hashes", result[0])
        self.assertIn({"name": "AL:nuget-restore-content-sha512", "value": "00" * 64}, result[0]["properties"])
        self.assertEqual(result[0]["properties"][0]["value"], "Desktop lock net10.0, SessionHost restore")

    def test_inconsistent_hash_and_wrong_algorithm_rejected(self):
        with self.assertRaisesRegex(ValueError, "Conflicting"):
            packages(self.lock, {"sample/2.0": base64.b64encode(b"x" * 64).decode()})
        with self.assertRaisesRegex(ValueError, "Expected NuGet SHA512"):
            packages(self.lock, {"other/3": "AAAA"})

    def test_archive_checksum_and_native_origin_are_distinct_from_restore_content_hash(self):
        with tempfile.TemporaryDirectory() as temp:
            cache = Path(temp)
            directory = cache / "sample" / "2.0"
            directory.mkdir(parents=True)
            archive = directory / "sample.2.0.nupkg"
            with zipfile.ZipFile(archive, "x") as z:
                z.writestr("Sample.nuspec", '<package><metadata><id>Sample</id><version>2.0</version><license type="expression">MIT</license></metadata></package>')
                z.writestr("runtimes/win-x64/native/sample.dll", b"fixture")
            raw = hashlib.sha512(archive.read_bytes()).digest()
            checksum = archive.with_suffix(".nupkg.sha512")
            checksum.write_text(base64.b64encode(raw).decode())
            (directory / ".nupkg.metadata").write_text(json.dumps({"contentHash": self.hash}))
            app = {"sample.dll": hashlib.sha256(b"fixture").hexdigest()}
            entry, = packages(self.lock, {}, cache, app)
            self.assertEqual(entry["hashes"], [{"alg": "SHA-512", "content": raw.hex()}])
            props = {p["name"]: p["value"] for p in entry["properties"]}
            self.assertEqual(props["AL:nuget-restore-content-sha512"], "00" * 64)
            self.assertEqual(props["AL:nuspec-license-expression"], "MIT")
            self.assertEqual(props["AL:verbatim-native-asset"], "runtimes/win-x64/native/sample.dll -> app/sample.dll")
            checksum.write_text(self.hash)
            with self.assertRaisesRegex(ValueError, "download checksum"):
                packages(self.lock, {}, cache, app)
