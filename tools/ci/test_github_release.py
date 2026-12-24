import contextlib
import hashlib
import io
import json
import unittest

import deliver
import github_release
from commands import Result
from scratch import folder

MAIN, BUILT, VERSION = "1" * 40, "2" * 40, "1.2.3-preview.4"


class GitHub:
    def __init__(self, releases=(), tag="", creation=0, **failing):
        """`failing` holds the exit code of a git command or of the listing."""
        self.releases, self.tag, self.creation, self.failing = list(releases), tag, creation, failing
        self.created, self.active, self.drafts = [], "me", []

    def __call__(self, arguments, cwd=None, log=None):
        if arguments[0] == "git":
            command = arguments[5].replace("-", "_")
            return Result(self.failing.get(command, 0), self.tag if command == "ls_remote" else "")
        if arguments[1:3] == ["auth", "switch"]:
            self.active = arguments[-1]
            return Result(0, "")
        if arguments[1] == "auth":
            return Result(0, json.dumps(dict(hosts={"github.com": [
                dict(login=login, active=login == self.active) for login in ("me", "o")]})))
        if arguments[2] == "list":
            shown = self.releases + (self.drafts if self.active == "o" else [])
            return Result(self.failing.get("listing", 0), json.dumps(shown))
        self.created.append(arguments)
        return Result(self.creation, "")


class GithubReleaseChecks(unittest.TestCase):
    def setUp(self):
        self.root = folder(self)
        self.package = deliver.folder(self.root, BUILT)
        self.package.mkdir(parents=True)
        self.name = f"AL-{VERSION}-win-x64.zip"
        (self.package / self.name).write_bytes(b"archive")
        self.sha = hashlib.sha256(b"archive").hexdigest()
        (self.package / "SHA256SUMS").write_text(f"{self.sha}  {self.name}\n", encoding="utf-8")
        (self.package / "delivery.json").write_text(json.dumps(dict(
            commit=BUILT, tree="t", version=VERSION, archive=self.name, sha256=self.sha, finished="now")),
            encoding="utf-8")
        deliver.mark_main(self.root, MAIN, dict(commit=BUILT, tree="t"))

    def publish(self, github, main=MAIN, **options):
        output = io.StringIO()
        with contextlib.redirect_stdout(output):
            done = github_release.publish(self.root, "o/r", main, self.root, github, **options)
        return done, output.getvalue()

    def test_the_verified_package_is_published_once(self):
        github = GitHub([dict(tagName="v0.0.1", isDraft=False)])
        self.assertTrue(self.publish(github)[0])
        command = github.created[0]
        self.assertEqual(command[3:7], [f"v{VERSION}", *(str(self.package / name) for name in
                                       (self.name, "SHA256SUMS", "bom.cdx.json"))])
        self.assertEqual(command[command.index("--target") + 1], MAIN)
        self.assertIn("--prerelease", command)
        self.assertIn("--generate-notes", command)
        notes = command[command.index("--notes") + 1]
        self.assertIn(self.sha, notes)
        self.assertIn(BUILT, notes)
        self.assertNotIn(str(self.root), notes)
        for draft in (False, True):
            github = GitHub([dict(tagName=f"v{VERSION}", isDraft=draft)])
            self.assertFalse(self.publish(github)[0])
            self.assertEqual(github.created, [])

    def test_a_draft_that_only_the_owner_sees_stops_a_release(self):
        github = GitHub()
        github.drafts = [dict(tagName=f"v{VERSION}", isDraft=True)]
        done, output = self.publish(github)
        self.assertFalse(done)
        self.assertIn("is a draft", output)
        self.assertEqual((github.created, github.active), ([], "me"))

    def test_what_stops_a_release(self):
        for reason, github, main in (("no package", GitHub(), "3" * 40), ("no main", GitHub(), None),
                                     ("no listing", GitHub(listing=1), MAIN), ("other history", GitHub(merge_base=1), MAIN),
                                     ("no tags", GitHub(ls_remote=1), MAIN), ("a tag", GitHub(tag="4\trefs/tags/v"), MAIN),
                                     ("other tools", GitHub(diff=1), MAIN)):
            with self.subTest(reason):
                self.assertFalse(self.publish(github, main)[0])
                self.assertEqual(github.created, [])
        for file in ("SHA256SUMS", self.name):
            original = (self.package / file).read_bytes()
            (self.package / file).write_bytes(b"changed")
            github = GitHub()
            self.assertFalse(self.publish(github)[0])
            self.assertEqual(github.created, [])
            (self.package / file).write_bytes(original)
        self.assertTrue(self.publish(GitHub())[0])

    def test_a_dry_run_and_a_refusal(self):
        github = GitHub()
        done, output = self.publish(github, dry_run=True)
        self.assertEqual((done, github.created), (False, []))
        self.assertIn("would publish", output)
        done, output = self.publish(GitHub(creation=1))
        self.assertFalse(done)
        self.assertIn("not published", output)


if __name__ == "__main__":
    unittest.main()
