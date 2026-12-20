import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2]
MOJIBAKE = ("\u00c2", "\u00e2\u20ac")


def source_text_errors(root):
    sources = [root / "README.md"]
    for folder in ("src", "tests"):
        sources.extend(path for path in (root / folder).rglob("*.cs")
                       if not {"bin", "obj"}.intersection(path.relative_to(root).parts))
    for source in sources:
        for line_number, line in enumerate(source.read_text(encoding="utf-8-sig").splitlines(), 1):
            if any(sequence in line for sequence in MOJIBAKE):
                yield f"{source.relative_to(root)}:{line_number}"


class SourceTextTests(unittest.TestCase):
    def test_source_has_no_mojibake(self):
        self.assertEqual(list(source_text_errors(ROOT)), [])


if __name__ == "__main__":
    unittest.main()
