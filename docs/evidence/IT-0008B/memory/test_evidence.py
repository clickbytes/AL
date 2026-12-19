"""Read-only checks on the archived measurements. No binaries or new workloads."""
import base64
import copy
import hashlib
import json
from pathlib import Path
import re
import sys
import unittest

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[3]
SERIES = HERE / "reserve-01"
sys.path.insert(0, str(ROOT / "spikes/AL.ReserveProbe"))
import verify


def load(name):
    return json.loads((SERIES / name).read_bytes())


class EvidenceTests(unittest.TestCase):
    def test_input_hashes(self):
        manifest = load("manifest.json")
        for path, digest in manifest["inputs"].items():
            with self.subTest(path=path):
                self.assertEqual(hashlib.sha256((ROOT / path).read_bytes()).hexdigest(), digest)

    def test_summary_recalculated(self):
        self.assertEqual(verify.summarize(SERIES), load("summary.json"))

    def test_all_terminal_records(self):
        for index, variant in enumerate("ABBAAB", 1):
            name = f"{index:02}-{variant}.json"
            with self.subTest(name=name):
                data = load(name)
                stream = base64.b64decode(data["stream"], validate=True).decode("ascii")
                found = re.findall(r"RS:([AB]):([a-z]+):([0-9:]+):WAIT", stream)
                points = data["diagnostic"]["points"]
                self.assertEqual(len(found), len(points))
                for (mode, phase, fields), point in zip(found, points, strict=True):
                    self.assertEqual((mode, phase), (variant, point["phase"]))
                    self.assertEqual(list(map(int, fields.split(":"))),
                                     [point[k] for k in ("attempt", "error", "committed", "reserved", "free")])
                self.assertEqual(len(points), 48)
                self.assertEqual(points[-3]["committed"], 352 * 1024**2)
                self.assertEqual(points[-2]["committed"], points[-3]["committed"])
                self.assertEqual(points[-2]["reserved"], (64 if variant == "B" else 0) * 1024**2)
                self.assertEqual(points[-1]["free"], (416 if variant == "B" else 352) * 1024**2)

    def test_reject_incomplete_or_inconsistent(self):
        data = load("02-B.json")
        changes = (
            (("activeAfter",), 1),
            (("childExitCode",), None),
            (("sameProcesses",), False),
            (("beforeResume", "commitBytes"), 0),
            (("diagnostic", "points", 1, "error"), 1455),
            (("diagnostic", "points", -2, "committed"), 360 * 1024**2),
            (("diagnostic", "points", -1, "free"), 0),
            (("stream",), ""),
        )
        for path, value in changes:
            with self.subTest(path=path):
                altered = copy.deepcopy(data)
                item = altered
                for key in path[:-1]:
                    item = item[key]
                item[path[-1]] = value
                with self.assertRaises(ValueError):
                    verify.check_run(altered, 1, "B")


if __name__ == "__main__":
    unittest.main()
