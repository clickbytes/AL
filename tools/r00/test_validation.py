import json
from pathlib import Path
import unittest

from validation import check_refusal

EVIDENCE = Path(__file__).resolve().parents[2] / "docs/evidence/IT-0005/review/memory-detail.json"


class RefusalTests(unittest.TestCase):
    def setUp(self):
        self.trial = json.loads(EVIDENCE.read_bytes())

    def test_recorded_failure(self):
        check_refusal(self.trial)

    def test_missing_observations(self):
        self.trial["memory"] = None
        with self.assertRaises(ValueError):
            check_refusal(self.trial)

    def test_other_error(self):
        self.trial["memory"]["firstError"] = 8
        with self.assertRaises(ValueError):
            check_refusal(self.trial)

    def test_timeout(self):
        self.trial["failure"] = "Read timeout"
        with self.assertRaises(ValueError):
            check_refusal(self.trial)

    def test_wrong_boundary(self):
        self.trial["diagnostic"]["points"][-2]["peakJobMemoryUsed"] = 410000000
        with self.assertRaises(ValueError):
            check_refusal(self.trial)

    def test_ownership_lost(self):
        self.trial["sameProcesses"] = False
        with self.assertRaises(ValueError):
            check_refusal(self.trial)


if __name__ == "__main__":
    unittest.main(verbosity=2)
