"""Read-only cross-check for the archived first series, separate from the run-time classifier."""
import base64
import hashlib
import json
from pathlib import Path
import re
import unittest

FOLDER = Path(__file__).resolve().parent / "events-01"
ROOT = FOLDER.parents[4]


class ObservationTests(unittest.TestCase):
    def test_hashes(self):
        manifest = json.loads((FOLDER / "manifest.json").read_bytes())
        for path, digest in manifest["inputs"].items():
            with self.subTest(path=path):
                self.assertEqual(hashlib.sha256((ROOT / path).read_bytes()).hexdigest(), digest)

    def test_recorded_series(self):
        files = sorted(FOLDER.glob("0*.json"))
        self.assertEqual(len(files), 8)
        keys = set()
        for path in files:
            with self.subTest(path=path.name):
                d = json.loads(path.read_bytes())
                keys.add(d["completionKey"])
                self.assertEqual({p["completionKey"] for p in d["packets"]}, {d["completionKey"]})
                self.assertEqual([p["code"] for p in d["packets"]],
                                 [6, 6, 4] if d["control"] else [6, 6, 10, 4])
                self.assertEqual({p["processId"] for p in d["packets"] if p["code"] == 6},
                                 {d["root"]["pid"], d["child"]["pid"]})
                self.assertEqual((d["rootExitCode"], d["childExitCode"], d["activeAfter"]), (79, 79, 0))
                self.assertTrue(d["initialTree"] and d["sameProcesses"] and d["recovered"])
                text = base64.b64decode(d["stream"], validate=True).decode("ascii")
                lines = re.findall(r"EV:([a-z]+):([0-9:]+):([RC-]):([RC-]):WAIT", text)
                self.assertEqual(len(lines), len(d["points"]))
                self.assertGreater(text.index("EV-RECOVERED-z"), text.index("EV:release:"))
                for point, (phase, fields, before, after) in zip(d["points"], lines, strict=True):
                    self.assertEqual((phase, before, after), (point["phase"], point["before"], point["after"]))
                    self.assertEqual(list(map(int, fields.split(":"))),
                                     [point[k] for k in ("attempt", "error", "committed", "reserved", "free")])
                self.assertEqual(d["points"][-1]["free"], 416 * 1024**2)
                cap = d["limitMiB"] * 1024**2
                if d["control"]:
                    self.assertEqual(d["points"][-2]["committed"], 192 * 1024**2)
                    self.assertLess(d["afterWork"]["peakJobMemoryUsed"], cap)
                    continue
                limit_packet = d["packets"][2]
                last, refusal = d["points"][-3:-1]
                self.assertEqual(limit_packet["stage"], "response")
                self.assertEqual(limit_packet["processId"], d["child"]["pid"])
                self.assertEqual(limit_packet["sequence"], refusal["sequence"])
                self.assertLessEqual(refusal["responseUs"], limit_packet["receiptUs"])
                self.assertLessEqual(limit_packet["receiptUs"], refusal["endUs"])
                self.assertEqual((refusal["before"], refusal["after"], refusal["error"]), ("R", "R", 1455))
                for field in ("rootPrivateUsage", "childPrivateUsage", "committed", "reserved"):
                    self.assertEqual(last[field], refusal[field])
                self.assertEqual(refusal["peakJobMemoryUsed"] - last["peakJobMemoryUsed"], 8 * 1024**2)
                self.assertLess(last["peakJobMemoryUsed"], cap)
                self.assertGreater(refusal["peakJobMemoryUsed"], cap)
        self.assertEqual(len(keys), 8)


if __name__ == "__main__":
    unittest.main()
