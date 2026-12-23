import datetime
import json
from pathlib import Path
import shutil
import unittest

import deliver
import results
from scratch import folder

COMMIT, TREE = "a" * 40, "b" * 40


def outcome(mode, passed=True, delivered=False, sdk="10.0.100"):
    return dict(commit=COMMIT, tree=TREE, mode=mode, passed=passed, sdk=sdk, seconds=7, delivered=delivered,
                steps=[dict(name="private data", passed=passed, seconds=1)])


class ResultTests(unittest.TestCase):
    def setUp(self):
        self.root = folder(self)

    def find(self, mode, sdk="10.0.100", delivered=False):
        return results.lookup(self.root, TREE, mode, sdk, delivered)

    def test_record_holds_every_field(self):
        at = datetime.datetime(2026, 1, 2, tzinfo=datetime.timezone.utc)
        data = json.loads(results.record(self.root, outcome("fast"), at).read_text())
        self.assertEqual(data, dict(outcome("fast"), finished=at.isoformat()))

    def test_full_satisfies_fast_and_never_the_reverse(self):
        results.record(self.root, outcome("full"))
        self.assertEqual(self.find("fast")["mode"], "full")
        shutil.rmtree(self.root / "results")
        results.record(self.root, outcome("fast"))
        self.assertIsNone(self.find("full"))

    def test_failure_and_other_sdk_do_not_count(self):
        results.record(self.root, outcome("fast", passed=False))
        self.assertIsNone(self.find("fast"))
        results.record(self.root, outcome("full"))
        self.assertIsNotNone(self.find("fast"))
        self.assertIsNone(self.find("fast", sdk="10.0.200"))

    def test_delivery_must_be_recorded_and_still_kept(self):
        results.record(self.root, outcome("full"))
        self.assertIsNone(self.find("full", delivered=True))
        results.record(self.root, outcome("full", delivered=True))
        self.assertIsNone(self.find("full", delivered=True))
        kept = deliver.folder(self.root, COMMIT)
        kept.mkdir(parents=True)
        (kept / "delivery.json").write_text("{\"commit\": \"x\"}")
        self.assertEqual(self.find("full", delivered=True)["commit"], COMMIT)

    def test_line(self):
        self.assertEqual(results.line(outcome("full")), "CI PASSED earlier for the same tree (commit aaaaaaaa, full)")


if __name__ == "__main__":
    unittest.main()
