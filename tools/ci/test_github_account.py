import contextlib
import io
import json
import unittest

import github_account
from commands import Result

COMMAND = ["gh", "api", "--method", "POST", "x"]


class Accounts:
    """Stands in for gh with its accounts."""

    def __init__(self, logins, active, fail=None):
        self.logins, self.active, self.fail, self.written = logins, active, fail, []

    def __call__(self, arguments, cwd=None, log=None):
        if arguments[1:3] == ["auth", "status"]:
            hosts = {"github.com": [dict(login=each, active=each == self.active) for each in self.logins]}
            return Result(0, json.dumps(dict(hosts=hosts)))
        if arguments[1:3] == ["auth", "switch"]:
            if arguments[-1] == self.fail:
                return Result(1, "")
            self.active = arguments[-1]
            return Result(0, "")
        self.written.append(self.active)
        if self.fail == "write":
            raise OSError("stopped")
        return Result(0, "done")


class AccountTests(unittest.TestCase):
    def test_the_owner_writes_and_the_account_returns(self):
        for logins, active, writer in ((["me", "Owner"], "me", "Owner"), (["me", "Owner"], "Owner", "Owner"),
                                       (["me"], "me", "me"), ([], None, None)):
            with self.subTest(logins=logins, active=active):
                gh = Accounts(logins, active)
                self.assertEqual(github_account.write("owner/r", COMMAND, gh).output, "done")
                self.assertEqual((gh.written, gh.active), ([writer], active))

    def test_the_account_returns_after_an_error(self):
        gh = Accounts(["me", "owner"], "me", fail="write")
        with self.assertRaises(OSError):
            github_account.write("owner/r", COMMAND, gh)
        self.assertEqual(gh.active, "me")

    def test_a_failed_switch_is_harmless_or_named(self):
        gh = Accounts(["me", "owner"], "me", fail="owner")
        github_account.write("owner/r", COMMAND, gh)
        self.assertEqual((gh.written, gh.active), (["me"], "me"))
        output = io.StringIO()
        with contextlib.redirect_stdout(output):
            github_account.write("owner/r", COMMAND, Accounts(["me", "owner"], "me", fail="me"))
        self.assertIn("could not be restored", output.getvalue())


if __name__ == "__main__":
    unittest.main()
