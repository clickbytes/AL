import json
from pathlib import Path
import sys
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import history


class HistoryTests(unittest.TestCase):
    def test_exact_frozen_history(self):
        stored = history.MANIFEST.with_name("history.json")
        restored = history.build()
        self.assertEqual(stored.read_bytes(), (json.dumps(restored, indent=2) + "\n").encode())
        self.assertEqual(len(restored["entries"]), 162)

    def test_exit_required(self):
        for value in (None, True, 259, "0"):
            with self.assertRaises(ValueError):
                history.identity("root", 1, "1234", value)

    def test_creation_precision(self):
        for value in (123456789012345679.0, "0", "01234", "12.5", "9223372036854775808"):
            with self.assertRaises(ValueError):
                history.identity("root", 1, value, 0)
        item = history.identity("root", 1, 123456789012345679, 0)
        self.assertEqual(item["createdFileTime"], "123456789012345679")

    def test_unconfirmed_cleanup(self):
        with self.assertRaises(ValueError):
            list(history.records({"activeAfter": 1}))
        with self.assertRaises(ValueError):
            list(history.records({"beforeCrash": {}, "status": "FAIL"}))


if __name__ == "__main__":
    unittest.main(verbosity=2)
