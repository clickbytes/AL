"""Offline replay of group-01 and targeted negative cases on private, in-memory copies."""
from hashlib import sha256
import json
from pathlib import Path
import unittest

from verify import LIMIT, MIB, ORDER, STEP, name, check_run, summarize, verdict

ROOT = Path(__file__).resolve().parents[2]
SERIES = ROOT / "docs/evidence/IT-0008C/group-commit/group-01"


def read(file):
    return json.loads((SERIES / file).read_bytes())


def original():
    return read("02-A-limit.json")


def classify(data):
    row = check_run(data, "A", False)
    summary = read("summary.json")
    rows = summary["rows"]
    rows[1] = row
    return verdict(rows, summary["pairs"])


class TestSeries(unittest.TestCase):
    def test_replay(self):
        hashes = (SERIES.parent / "data.sha256").read_text().splitlines()
        self.assertEqual(len(hashes), 18)
        for line in hashes:
            digest, path = line.split("  ", 1)
            self.assertEqual(sha256((SERIES.parent / path).read_bytes()).hexdigest(), digest.lower(), path)
        manifest = read("manifest.json")
        for path, digest in manifest["inputs"].items():
            self.assertEqual(sha256((ROOT / path).read_bytes()).hexdigest(), digest, path)
        self.assertEqual(summarize(SERIES), read("summary.json"))
        for index, (variant, control) in enumerate(ORDER, 1):
            data = read(name(index, variant, control) + ".json")
            for marker in ["parentBefore", "parentAfter"]:
                self.assertEqual(data[marker]["usage"]["currentBytes"], data[marker]["privateBytes"])
            for p in data["points"]:
                self.assertEqual(p["usage"]["currentBytes"], p["childPrivateUsage"] + p["rootPrivateUsage"])
                self.assertEqual(p["usage"]["peakBytes"], p["peakJobMemoryUsed"])
            if not control:
                self.assertEqual(data["points"][-2]["peakJobMemoryUsed"],
                                 data["points"][-3]["peakJobMemoryUsed"] + STEP)

    def test_single_byte(self):
        for metric in ("U", "P"):
            data = original()
            sample = data["points"][4]
            if metric == "U":
                sample["usage"]["currentBytes"] = LIMIT + 1
            else:
                sample["childPrivateUsage"] = LIMIT + 1 - sample["rootPrivateUsage"]
            self.assertEqual(classify(data), "FAIL")

    def test_conservative_only(self):
        data = original()
        data["points"][4]["usage"]["currentBytes"] = LIMIT - STEP + 1
        self.assertFalse(check_run(data, "A", False)["observedExcess"])
        self.assertEqual(classify(data), "FAIL")

    def test_incomplete_calibration(self):
        for field, value in [("available", False), ("returned", 8), ("error", 5),
                             ("currentBytes", None), ("currentBytes", 64*MIB)]:
            data = original()
            data["parentAfter"]["usage"][field] = value
            self.assertEqual(classify(data), "INCONCLUSIVE")

    def test_control_calibration(self):
        data = read("01-A-control.json")
        data["points"][-1]["usage"]["currentBytes"] += 4*MIB
        row = check_run(data, "A", True)
        self.assertFalse(row["U"]["calibrated"])

    def test_bad_evidence(self):
        for modify in [
            lambda d: d["points"][3]["usage"].update(limitFlags=0),
            lambda d: d["beforeUsage"].update(rawLimit=LIMIT-1),
            lambda d: d["points"][-2].update(after="C"),
            lambda d: d["points"][-2].update(error=5),
            lambda d: d.update(recovered=False),
            lambda d: d.update(activeAfter=1),
            lambda d: d.update(childExitCode=0),
            lambda d: d.update(sameProcesses=False),
            lambda d: d["child"].update(createdFileTime="1"),
        ]:
            data = original()
            modify(data)
            with self.assertRaises(ValueError):
                classify(data)

    def test_packet_attribution(self):
        for field in ("processId", "completionKey", "sequence", "receiptUs"):
            data = original()
            packet = next(p for p in data["packets"] if p["code"] == 10)
            packet[field] = 0
            self.assertEqual(classify(data), "FAIL")
            data["packets"].remove(packet)
            self.assertEqual(classify(data), "INCONCLUSIVE")


if __name__ == "__main__":
    unittest.main()
