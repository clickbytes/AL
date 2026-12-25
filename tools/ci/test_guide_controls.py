import unittest

from guide_controls import literals, missing, phrases


class LiteralTests(unittest.TestCase):
    def test_kinds_of_literals(self):
        for code, texts in (
                ('Say("Close pane");', ["Close pane"]),
                ('Say("Close " +\n    "pane");', ["Close pane"]),
                (r'Say("a \"b\" \u2026");', ['a "b" …']),
                ('Say(@"C:\\x ""y""");', ['C:\\x "y"']),
                ('Say("""a "b" c""");', ['a "b" c']),
                ('Say($"End {name}?");', ["End {}?"]),
                ('Say($"End {(one ? "it" : "all")} now");', ["it", "all", "End {} now"]),
                ('Say($"{{x}} {y:0.0}");', ["{x}} {}"]),
                ('Say($$"""{"a":{{b}}}""");', ['{"a":{}}'])):
            with self.subTest(code):
                self.assertEqual(sorted(literals(code)), sorted(texts))

    def test_comments_and_characters_are_no_texts(self):
        self.assertEqual(list(literals("// \"a\"\n/* \"b\" */ var c = '\"'; Say(\"d\");")), ["d"])


class GuideTests(unittest.TestCase):
    def test_phrases(self):
        text = "Open **Settings → Keyboard**.\n```\n**code**\n```\nSelect **Apply:** or `**no**`."
        self.assertEqual(list(phrases(text)), [(1, "Settings"), (1, "Keyboard"), (5, "Apply")])

    def test_missing_phrase_and_unused_exception(self):
        guides = {"g.md": "**Close pane** and\n**Detach pane** and **Note**"}
        self.assertEqual(missing(guides, ["Close pane"], frozenset({"Note"})), ["g.md:2: Detach pane"])
        self.assertEqual(missing(guides, ["Close pane", "Detach pane"], frozenset({"Note", "Old"})),
                         ["unused exception: Old"])


if __name__ == "__main__":
    unittest.main()
