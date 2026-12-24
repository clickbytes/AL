import unittest

from commands import Result
from doc_links import broken, index, links

TRACKED = ["README.md", "docs/a.md", "docs/b c.md", "docs/img/x.png", "docs/f(1).md"]


def check(text, document="docs/a.md"):
    return broken({document: text}, TRACKED, ["tools/Sub"])


class LinkTests(unittest.TestCase):
    def test_each_kind_of_link(self):
        for text in ("[x](gone.md)", "![x](gone.md)", '[x](gone.md "Title")', "[x]: gone.md", "[x](<gone.md>)",
                     "[![x](img/x.png)](gone.md)", "[![x](gone.md)](a.md)"):
            with self.subTest(text):
                self.assertEqual(check("first\n" + text), ["docs/a.md:2: gone.md"])

    def test_existing_targets(self):
        self.assertEqual(check("[a](../README.md) [b](b%20c.md) ![c](img/x.png) [d](img/) [e](/docs/a.md)\n"
                               "[f](<b c.md>) [g](f(1).md)\n[h]: a.md#part \"T\""), [])

    def test_case_must_match(self):
        self.assertEqual(check("[a](A.md)"), ["docs/a.md:1: A.md"])

    def test_urls_anchors_fragments_and_queries(self):
        self.assertEqual(check("[a](https://x.test/y) [b](mailto:a@x.test) [c](//x.test) [d](#part) "
                               "[e](a.md#part) [f](a.md?plain=1) [^1]: note"), [])
        self.assertEqual(check("[a](gone.md#part)"), ["docs/a.md:1: gone.md#part"])

    def test_code_is_ignored(self):
        text = "```md\n[a](gone.md)\n```\n~~~~\n~~~\n[b](gone.md)\n~~~~\n`[c](gone.md)` [d](late.md)"
        self.assertEqual(check(text), ["docs/a.md:8: late.md"])
        self.assertEqual(list(links("``` `x` ```\n[a](b)")), [(2, "b")])

    def test_submodule_targets_are_skipped(self):
        self.assertEqual(check("[a](../tools/Sub/Reader.cs) [b](../tools/Sub)"), [])
        self.assertEqual(check("[a](../tools/Subway)"), ["docs/a.md:1: ../tools/Subway"])

    def test_tool_inputs_are_skipped(self):
        for document in ("START.MD", "docs/evidence/IT/plan.md"):
            self.assertEqual(check("[a](gone.md)", document), [])

    def test_index_separates_submodules(self):
        output = "100644 aaa 0\tREADME.md\x00160000 bbb 0\ttools/Sub\0"
        self.assertEqual(index("x", lambda arguments: Result(0, output)), (["README.md"], ["tools/Sub"]))


if __name__ == "__main__":
    unittest.main()
