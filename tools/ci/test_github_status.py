import contextlib
import io
import json
import unittest

import github_status as status
from commands import Result

SHA = "e" * 40


class Gh:
    def __init__(self, code=0, output=""):
        self.calls, self.result = [], Result(code, output)

    def __call__(self, arguments, cwd=None, log=None):
        self.calls.append(arguments)
        return self.result


def quiet(function, *arguments):
    output = io.StringIO()
    with contextlib.redirect_stdout(output):
        value = function(*arguments)
    return value, output.getvalue()


class StatusTests(unittest.TestCase):
    def test_vocabulary(self):
        self.assertEqual(status.passed(394.7), "passed in 394 s")
        self.assertEqual(status.failed(["Windows programs"]), "failed: Windows programs")
        self.assertEqual(status.failed([r"C:\secret"]), "failed")
        longest = status.failed(list(status.STEPS) * 3)
        self.assertLessEqual(len(longest), 140)
        for text in (longest, status.RUNNING, status.REUSED, status.BUSY, status.UNFINISHED):
            status.check(text)

    def test_refused_descriptions_are_not_sent(self):
        for text in (r"failed in a\b", "failed in F:/Build", "at c:temp", "see /Users/someone", "see /users/x", "x" * 141):
            with self.subTest(text):
                gh = Gh()
                sent, output = quiet(status.post, "o/r", SHA, "failure", "fast", text, gh)
                self.assertEqual((sent, gh.calls, output.count("\n")), (False, [], 1))

    def test_post(self):
        gh = Gh()
        self.assertTrue(status.post("o/r", SHA, "success", "full", "passed in 1 s", gh))
        self.assertEqual(gh.calls[1:], [["gh", "api", "--method", "POST", f"repos/o/r/statuses/{SHA}", "-f",
                                         "state=success", "-f", "context=AL local CI (full)", "-f",
                                         "description=passed in 1 s"]])

    def test_a_failing_gh_never_raises(self):
        for code in (1, 127):
            sent, output = quiet(status.post, "o/r", SHA, "success", "fast", "passed in 1 s", Gh(code))
            self.assertEqual((sent, output.count("\n")), (False, 1))
        self.assertIsNone(status.read("o/r", SHA, Gh(1)))
        self.assertIsNone(status.read("o/r", SHA, Gh(0, "not json")))

    def test_read(self):
        entry = {"context": "AL local CI (fast)", "state": "success"}
        self.assertEqual(status.read("o/r", SHA, Gh(0, json.dumps({"statuses": [entry]}))),
                         {"AL local CI (fast)": entry})

    def test_repository(self):
        for url in ("https://github.com/o/r.git", "https://github.com/o/r", "https://name@github.com/o/r.git\n",
                    "git@github.com:o/r.git", "ssh://git@github.com/o/r.git", "ssh://git@github.com:443/o/r"):
            with self.subTest(url):
                self.assertEqual(status.repository(url), "o/r")
        for url in ("https://example.test/o/r.git", "https://github.com.example.test/o/r", "git@gitlab.com:o/r.git",
                    "https://github.com/o", "../r", ""):
            with self.subTest(url):
                self.assertIsNone(status.repository(url))


if __name__ == "__main__":
    unittest.main()
