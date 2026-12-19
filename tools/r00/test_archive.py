"""Negative controls for the local evidence archive. No process workloads."""
from pathlib import Path
import tempfile
import unittest

from audit import check_hashes
from publication import digest


class ArchiveTests(unittest.TestCase):
    def setUp(self):
        work = tempfile.TemporaryDirectory()
        self.addCleanup(work.cleanup)
        self.root = Path(work.name) / "scope"
        self.root.mkdir()
        self.file = self.root / "trial.json"
        self.file.write_bytes(b'{"status":"FAIL"}\n')
        self.manifest = self.root / "archive.sha256"
        self.entry = digest(self.file) + "  trial.json\n"
        self.manifest.write_text(self.entry)

    def test_exact_bytes(self):
        self.assertEqual(check_hashes(self.root, self.manifest), 1)
        self.file.write_bytes(b'{"status":"PASS"}\n')
        with self.assertRaisesRegex(ValueError, "SHA-256 mismatch"):
            check_hashes(self.root, self.manifest)

    def test_missing(self):
        self.file.unlink()
        with self.assertRaises(FileNotFoundError):
            check_hashes(self.root, self.manifest)

    def test_duplicate(self):
        self.manifest.write_text(self.entry * 2)
        with self.assertRaisesRegex(ValueError, "Unexpected path"):
            check_hashes(self.root, self.manifest)

    def test_escape(self):
        other = self.root.parent / self.file.name
        other.write_bytes(self.file.read_bytes())
        self.manifest.write_text(self.entry.replace("trial.json", "../trial.json"))
        with self.assertRaisesRegex(ValueError, "Unexpected path"):
            check_hashes(self.root, self.manifest)

    def test_empty(self):
        self.manifest.write_bytes(b"")
        with self.assertRaisesRegex(ValueError, "No checksums"):
            check_hashes(self.root, self.manifest)


if __name__ == "__main__":
    unittest.main(verbosity=2)
