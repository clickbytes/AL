import datetime
import hashlib
import json
from pathlib import Path
import unittest

import deliver
from commands import Result
from scratch import folder

COMMIT, TREE, VERSION = "c" * 40, "d" * 40, "1.2.3-preview.4"


class Tools:
    """Stands in for the three release tools."""

    def __init__(self, failing=None, payload=b"zip"):
        self.calls, self.failing, self.payload = [], failing, payload

    def __call__(self, arguments, cwd=None, log=None):
        script, rest = Path(arguments[2]).name, arguments[3:]
        self.calls.append((script, rest))
        if script == self.failing:
            return Result(1, "", "ValueError: broken stage")
        if script == "preview_package.py":
            output = Path(rest[1])
            output.mkdir()
            archive = output / f"AL-{VERSION}-win-x64.zip"
            archive.write_bytes(self.payload)
            (output / "release-manifest.json").write_text(json.dumps(dict(packageVersion=VERSION)))
            (output / "SHA256SUMS").write_text(f"{hashlib.sha256(self.payload).hexdigest()}  {archive.name}\n")
        if script == "preview_bom.py":
            Path(rest[2]).write_text("{}")
        return Result(0, "")


class DeliverTests(unittest.TestCase):
    def setUp(self):
        self.root = folder(self)

    def run_delivery(self, tools, commit=COMMIT, keep=5, day=1):
        at = datetime.datetime(2026, 1, day, tzinfo=datetime.timezone.utc)
        return deliver.deliver(self.root, Path("source"), Path("stage"), Path("acceptance"), commit, TREE, "cache",
                               keep=keep, run=tools, now=at)

    def test_three_steps_and_the_record(self):
        tools = Tools()
        archive = self.run_delivery(tools)
        self.assertEqual([script for script, _ in tools.calls],
                         ["preview_package.py", "preview_bom.py", "verify_preview_zip.py"])
        self.assertEqual(tools.calls[1][1][-2:], ["--nuget-cache", "cache"])
        self.assertEqual(tools.calls[2][1][1], hashlib.sha256(b"zip").hexdigest())
        self.assertEqual({path.name for path in archive.parent.iterdir()},
                         {archive.name, "SHA256SUMS", "bom.cdx.json", "delivery.json", "release-manifest.json"})
        data = json.loads((archive.parent / "delivery.json").read_text())
        self.assertEqual(data["bomSha256"], hashlib.sha256(b"{}").hexdigest())
        self.assertEqual((data["commit"], data["tree"], data["version"], data["archive"], data["sha256"]),
                         (COMMIT, TREE, VERSION, archive.name, hashlib.sha256(b"zip").hexdigest()))

    def test_a_failed_step_leaves_no_delivery(self):
        with self.assertRaisesRegex(deliver.DeliveryError, "verify_preview_zip.py failed.*\n.*broken stage"):
            self.run_delivery(Tools("verify_preview_zip.py"))
        self.assertEqual(list((self.root / "delivered").iterdir()), [])

    def test_keeps_the_newest_and_the_one_just_made(self):
        for day, letter in ((5, "1"), (6, "2"), (7, "3")):
            self.run_delivery(Tools(), letter * 40, keep=3, day=day)
        (self.root / "delivered" / "notes").mkdir()
        # The newest delivery has the oldest time: it stays.
        self.run_delivery(Tools(), "4" * 40, keep=3, day=1)
        self.assertEqual({path.name for path in (self.root / "delivered").iterdir()},
                         {"2" * 40, "3" * 40, "4" * 40, "notes"})

    def test_the_delivery_of_main_is_never_removed(self):
        self.run_delivery(Tools(), "1" * 40, day=1)
        deliver.mark_main(self.root, "9" * 40, dict(commit="1" * 40, tree=TREE))
        for day, letter in ((2, "2"), (3, "3"), (4, "4")):
            self.run_delivery(Tools(), letter * 40, keep=2, day=day)
        self.assertEqual({path.name for path in (self.root / "delivered").iterdir()},
                         {"1" * 40, "3" * 40, "4" * 40, deliver.MAIN})
        self.assertEqual(deliver.main_commit(self.root), "1" * 40)

    def test_a_repeated_delivery_of_main_updates_its_record(self):
        self.run_delivery(Tools(), "1" * 40)
        deliver.mark_main(self.root, "9" * 40, dict(commit="1" * 40, tree=TREE))
        self.run_delivery(Tools(payload=b"other"), "1" * 40)
        data = json.loads((self.root / "delivered" / deliver.MAIN).read_text(encoding="utf-8"))
        self.assertEqual((data["main"], data["commit"], data["sha256"]),
                         ("9" * 40, "1" * 40, hashlib.sha256(b"other").hexdigest()))
        # Another commit is not the one of main, so the record stays.
        self.run_delivery(Tools(), "2" * 40)
        self.assertEqual(json.loads((self.root / "delivered" / deliver.MAIN).read_text(encoding="utf-8")), data)

    def test_a_delivery_in_use_stays_whole_and_goes_later(self):
        self.run_delivery(Tools(), "1" * 40, day=1)
        old = self.root / "delivered" / ("1" * 40)
        with open(old / "SHA256SUMS", "rb"):
            self.run_delivery(Tools(), "2" * 40, keep=1, day=2)
            self.assertEqual({path.name for path in old.iterdir()},
                             {f"AL-{VERSION}-win-x64.zip", "SHA256SUMS", "bom.cdx.json", "delivery.json",
                              "release-manifest.json"})
        self.run_delivery(Tools(), "3" * 40, keep=1, day=3)
        self.assertEqual({path.name for path in (self.root / "delivered").iterdir()}, {"3" * 40})

    def test_environment_of_the_tools(self):
        environment = {"PSModulePath": "x", "GIT_CONFIG_COUNT": "1"}
        deliver.prepare(environment)
        self.assertEqual(environment, {"GIT_CONFIG_COUNT": "2", "GIT_CONFIG_KEY_1": "safe.directory",
                                       "GIT_CONFIG_VALUE_1": "*"})


if __name__ == "__main__":
    unittest.main()
