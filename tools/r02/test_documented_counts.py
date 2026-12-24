"""The documents state how many projects and test programs there are. They must say what the solution holds."""
from pathlib import Path
import re
import unittest
from xml.etree import ElementTree

ROOT = Path(__file__).resolve().parents[2]


class DocumentedCounts(unittest.TestCase):
    def setUp(self):
        projects = [item.get("Path") for item in ElementTree.parse(ROOT / "AL.slnx").iter("Project")]
        self.source = sum(path.startswith("src/") for path in projects)
        self.tests = sum(path.startswith("tests/") for path in projects)
        self.unit = sum(path.startswith("tests/Unit/") for path in projects)
        # DesktopDpi runs with the unit tests.
        self.programs = self.unit + 1

    def stated(self, document, pattern):
        found = re.search(pattern, (ROOT / document).read_text(encoding="utf-8"))
        self.assertIsNotNone(found, f"{document} no longer says: {pattern}")
        return tuple(int(number) for number in found.groups())

    def test_architecture(self):
        document = "docs/ARCHITECTURE.md"
        self.assertEqual(self.stated(document, r"has (\d+) source and (\d+) test projects"), (self.source, self.tests))
        self.assertEqual(self.stated(document, r"Unit tests are (\d+) console programs"), (self.programs,))

    def test_tests_readme(self):
        document = "tests/README.md"
        self.assertEqual(self.stated(document, r"\| (\d+) console programs"), (self.unit,))
        self.assertEqual(self.stated(document, r"It is the (\d+)th program"), (self.programs,))
        self.assertEqual(self.stated(document, r"Expect (\d+) programs"), (self.programs,))


if __name__ == "__main__":
    unittest.main()
