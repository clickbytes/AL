import unittest

from private_data import rules, scan

CHECKS = rules("someone", "someone@example.test")


def patch(*added, message="Message", path="docs/a.md"):
    return ["\0" + "a" * 40, message, "", f"diff --git a/{path} b/{path}", "--- a/" + path, "+++ b/" + path,
            "@@ -0,0 +1 @@", *added]


class PrivateDataTests(unittest.TestCase):
    def names(self, lines):
        return [name for _, _, name in scan(lines, CHECKS)]

    def test_added_lines(self):
        for text, name in ((r"+C:\Users\someone\x", "user folder"), (r"+C:\\Users\\Someone\\x", "user folder"),
                           ("+/home/someone", "user folder"), ("+mail someone@example.test", "e-mail address"),
                           ("+gh" + "p_" + "a" * 36, "GitHub token"), ("+sk" + "-ant-" + "a" * 30, "API key"),
                           ("+-----BEGIN " + "PRIVATE KEY-----", "private key")):
            with self.subTest(name):
                self.assertEqual(self.names(patch(text)), [name])

    def test_ordinary_text(self):
        self.assertEqual(self.names(patch(r"+C:\Users\other\x", "+someone wrote this", "+task-force-for-the-new-terminal",
                                          r"-C:\Users\someone\removed", r"+C:\Users\someoneelse")), [])

    def test_message_and_location(self):
        lines = patch(r"+C:\Users\someone", message="By someone@example.test", path="b.txt")
        self.assertEqual(scan(lines, CHECKS), [("a" * 8, "commit message", "e-mail address"),
                                               ("a" * 8, "b.txt", "user folder")])

    def test_each_commit_is_read(self):
        lines = patch(r"+C:\Users\someone") + patch(r"-C:\Users\someone")
        self.assertEqual(self.names(lines), ["user folder"])


if __name__ == "__main__":
    unittest.main()
