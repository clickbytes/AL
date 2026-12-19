"""Classifier controls only. Never open a process or inject a completion packet."""
from pathlib import Path
import sys
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[4] / "spikes/AL.JobEventsProbe"))
from verify import classify_packets


def fixture():
    return {
        "root": {"pid": 100}, "child": {"pid": 200}, "completionKey": 41, "control": False,
        "points": [{"sequence": 3, "sendUs": 10000, "endUs": 270000}, {}],
        "packets": [
            {"stage": "startup", "code": 6, "completionKey": 41, "processId": 100},
            {"stage": "startup", "code": 6, "completionKey": 41, "processId": 200},
            {"stage": "response", "code": 10, "completionKey": 41, "processId": 200,
             "sequence": 3, "receiptUs": 15000},
        ],
    }


class EventClassifier(unittest.TestCase):
    def test_in_window(self):
        trial = fixture()
        self.assertEqual(classify_packets(trial)["attribution"], "EXPECTED")
        trial["packets"][-1].update(stage="grace", receiptUs=269999)
        self.assertEqual(classify_packets(trial)["attribution"], "EXPECTED")

    def test_wrong_recipient_or_window(self):
        for field, value in (("processId", 100), ("completionKey", 99), ("stage", "before"),
                             ("sequence", 2), ("receiptUs", 270001), ("receiptUs", 9999)):
            with self.subTest(field=field, value=value):
                trial = fixture()
                trial["packets"][-1][field] = value
                self.assertEqual(classify_packets(trial)["attribution"], "UNEXPECTED")

    def test_missing_or_different_event(self):
        trial = fixture()
        for code in (9, 11):
            trial["packets"][-1]["code"] = code
            self.assertEqual(classify_packets(trial)["attribution"], "INCONCLUSIVE")
        trial["packets"].pop()
        self.assertEqual(classify_packets(trial)["attribution"], "INCONCLUSIVE")

    def test_control_requires_registered_processes_and_no_limit_packet(self):
        trial = fixture()
        trial["control"] = True
        self.assertEqual(classify_packets(trial)["attribution"], "UNEXPECTED")
        trial["packets"].pop()
        self.assertEqual(classify_packets(trial)["attribution"], "EXPECTED")
        trial["packets"].pop()
        self.assertEqual(classify_packets(trial)["attribution"], "INCONCLUSIVE")


if __name__ == "__main__":
    unittest.main()
