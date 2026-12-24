import os
from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest import mock

from private_data import outgoing, rules, scan

CHECKS = rules("someone", "someone@example.test")


def patch(*added, message="Message", path="docs/a.md"):
    return ["\0" + "a" * 40, message, "\0", "", f"diff --git a/{path} b/{path}", "--- a/" + path, "+++ b/" + path,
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

    def test_an_added_line_that_looks_like_a_file_header(self):
        # The line "++ text" reads "+++ text" in a patch. It is content, and never a path to print.
        lines = patch(r"+++ C:\Users\someone", "+mail someone@example.test")
        self.assertEqual(scan(lines, CHECKS), [("a" * 8, "docs/a.md", "user folder"),
                                               ("a" * 8, "docs/a.md", "e-mail address")])

    def test_a_message_that_quotes_a_diff(self):
        lines = patch("+x", message="diff --git a/x b/x")
        lines.insert(2, "someone@example.test")
        self.assertEqual(self.names(lines), ["e-mail address"])

    def test_message_and_location(self):
        lines = patch(r"+C:\Users\someone", message="By someone@example.test", path="b.txt")
        self.assertEqual(scan(lines, CHECKS), [("a" * 8, "commit message", "e-mail address"),
                                               ("a" * 8, "b.txt", "user folder")])

    def test_each_commit_is_read(self):
        lines = patch(r"+C:\Users\someone") + patch(r"-C:\Users\someone")
        self.assertEqual(self.names(lines), ["user folder"])

    def test_encodings_and_line_ends_in_a_repository(self):
        with tempfile.TemporaryDirectory() as folder:
            def run(*arguments):
                subprocess.run(["git", "-C", folder, "-c", "user.name=t", "-c", "user.email=t@example.test",
                                "-c", "core.autocrlf=false", *arguments], check=True, capture_output=True)

            with mock.patch.dict(os.environ, {"GIT_CONFIG_GLOBAL": os.devnull, "GIT_CONFIG_NOSYSTEM": "1"}):
                for name in ("GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE"):
                    os.environ.pop(name, None)
                run("init", "-q")
                text = "first\r\nC:\\Users\\someone\\x\r\nlast\r\n"
                Path(folder, "utf16.log").write_bytes(text.encode("utf-16"))
                Path(folder, "cr.txt").write_bytes(b"first\rC:\\Users\\someone\rlast")
                Path(folder, "clean.bin").write_bytes(bytes(range(256)))
                Path(folder, "plus.txt").write_bytes(b"++ C:\\Users\\someone\n")
                run("add", ".")
                run("commit", "-q", "-m", "Files", "-m", "diff --git a/x b/x\nby someone@example.test")
                found = scan(outgoing(folder, "HEAD"), CHECKS)
        self.assertEqual([(path, name) for _, path, name in found],
                         [("commit message", "e-mail address"), ("cr.txt", "user folder"),
                          ("plus.txt", "user folder"), ("utf16.log", "user folder")])


if __name__ == "__main__":
    unittest.main()
