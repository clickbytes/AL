import base64
import unittest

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
        self.assertEqual(result[0]["hashes"][0]["content"], "00" * 64)
        self.assertEqual(result[0]["properties"][0]["value"], "Desktop lock net10.0, SessionHost restore")

    def test_inconsistent_hash_and_wrong_algorithm_rejected(self):
        with self.assertRaisesRegex(ValueError, "Conflicting"):
            packages(self.lock, {"sample/2.0": base64.b64encode(b"x" * 64).decode()})
        with self.assertRaisesRegex(ValueError, "Expected NuGet SHA512"):
            packages(self.lock, {"other/3": "AAAA"})
