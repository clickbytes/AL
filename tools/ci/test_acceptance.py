import json
import unittest

import acceptance
import candidate
from scratch import folder
from test_github_release import BUILT, TREE, VERSION, preview


class AcceptanceChecks(unittest.TestCase):
    def setUp(self):
        self.root = folder(self)
        name = f"AL-{VERSION}-win-x64.zip"
        self.sha = preview(self.root, name)
        self.output = self.root / "trial.json"
        (self.root / "SHA256SUMS").write_text(f"{self.sha}  {name}\n")
        delivery = dict(archive=name, sha256=self.sha, bomSha256=candidate.digest(self.root / "bom.cdx.json"),
                        commit=BUILT, tree=TREE, version=VERSION)
        (self.root / "delivery.json").write_text(json.dumps(delivery))

    def prepare(self, result, certificate=None, tree=TREE):
        acceptance.prepare(self.root, self.output, BUILT, tree, self.sha, certificate, lambda path: result)

    def test_only_the_two_pinned_images_are_inspected_and_no_trial_is_marked_passed(self):
        inspected = []

        def inspect(path):
            inspected.append(path)
            self.assertEqual(path.read_bytes(), path.name.encode())
            return dict(status="NotSigned")

        acceptance.prepare(self.root, self.output, BUILT, TREE, self.sha, None, inspect)
        self.assertEqual(tuple(p.name for p in inspected), candidate.IMAGES)
        self.assertFalse(any(p.exists() for p in inspected))
        record = json.loads(self.output.read_bytes())
        self.assertEqual(record["decision"], "PENDING")
        self.assertEqual(len(record["trials"]), 10)
        self.assertEqual({v["status"] for v in record["trials"].values()}, {"NOT RUN"})
        with self.assertRaises(FileExistsError):
            self.prepare(dict(status="NotSigned"))
        self.assertEqual(record, json.loads(self.output.read_bytes()))

    def test_wrong_tree_and_uncertain_or_unexpected_signatures_fail_closed(self):
        cert = "d" * 64
        valid = dict(status="Valid", timestamped=True, certificateSha256=cert)
        with self.assertRaises(ValueError):
            self.prepare(valid, cert, "0" * 40)
        for result, expected in ((valid, None), (dict(status="NotSigned"), cert),
                                 (dict(status="UnknownError"), None), (valid, "e" * 64),
                                 (dict(valid, timestamped=False), cert)):
            with self.subTest(result=result), self.assertRaises(ValueError):
                self.prepare(result, expected)
        self.assertFalse(self.output.exists())
        self.prepare(valid, cert)
        images = json.loads(self.output.read_bytes())["images"]
        self.assertTrue(all(v["authenticode"] == valid for v in images.values()))

    def test_image_changes_during_inspection_produce_no_record(self):
        def inspect(path):
            path.write_bytes(b"changed")
            return dict(status="NotSigned")

        with self.assertRaisesRegex(ValueError, "changed"):
            acceptance.prepare(self.root, self.output, BUILT, TREE, self.sha, None, inspect)
        self.assertFalse(self.output.exists())
