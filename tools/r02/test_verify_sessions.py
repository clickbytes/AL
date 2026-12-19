import json
import shutil
import tempfile
import unittest
from pathlib import Path

from verify_sessions import verify


ARCHIVE = Path(__file__).resolve().parents[2] / "docs" / "evidence" / "IT-0011"


class VerifySessionsTests(unittest.TestCase):
    def test_archived_rc03(self):
        verify(ARCHIVE, "rc03")

    def test_rejects_tampered_evidence(self):
        cases = (
            ("integration/rc03-admission-01.log", "inventory ", "other ", "admission"),
            ("integration/rc03-channels-01.log", "channel_data ", "", "channel outcomes"),
            ("integration/rc03-ownership-01.log", '"winners":8', '"winners":7', "ownership outcomes"),
            ("integration/rc03-terminal-01.log", "history=100", "history=101", "terminal record"),
            ("lifecycle/rc03-normal-01/absence.jsonl", '"seconds": 6', '"seconds": 4', "absence samples"),
            ("lifecycle/rc03-pair/first.json.observer.json", '"CanWrite":false', '"CanWrite":true', "observer"),
            ("lifecycle/rc03-from-q07/start.json", "5c4b39d0", "aaaaaaaa", "start metadata"),
        )
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            for name in ("integration", "lifecycle", "calibration", "build"):
                shutil.copytree(ARCHIVE / name, root / name)
            for name, old, new, issue in cases:
                with self.subTest(name=name):
                    path = root / name
                    original = path.read_text(encoding="utf-8")
                    self.assertIn(old, original)
                    path.write_text(original.replace(old, new, 1), encoding="utf-8")
                    with self.assertRaisesRegex(ValueError, issue):
                        verify(root, "rc03")
                    path.write_text(original, encoding="utf-8")
            path = root / "lifecycle/rc03-crash-01/return.json"
            report = json.loads(path.read_bytes())
            report["StartedUtcTicks"] += 1
            path.write_text(json.dumps(report), encoding="utf-8")
            with self.assertRaisesRegex(ValueError, "session or process identity"):
                verify(root, "rc03")


if __name__ == "__main__":
    unittest.main()
