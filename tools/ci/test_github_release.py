import contextlib
import hashlib
import io
import json
import unittest

import deliver
import github_release
from commands import Result
from scratch import folder

MAIN, BUILT = "1" * 40, "2" * 40


class GitHub:
    def __init__(self, releases=(), listing=0, ancestor=0, creation=0):
        self.releases, self.listing, self.ancestor, self.creation = list(releases), listing, ancestor, creation
        self.created = []

    def __call__(self, arguments, cwd=None, log=None):
        if arguments[0] == "git":
            return Result(self.ancestor, "")
        if arguments[2] == "list":
            return Result(self.listing, json.dumps(self.releases))
        self.created.append(arguments)
        return Result(self.creation, "")


class GithubReleaseChecks(unittest.TestCase):
    def setUp(self):
        self.root = folder(self)
        self.package = deliver.folder(self.root, BUILT)
        self.package.mkdir(parents=True)
        self.name = f"AL-{deliver.VERSION}-win-x64.zip"
        (self.package / self.name).write_bytes(b"archive")
        self.sha = hashlib.sha256(b"archive").hexdigest()
        (self.package / "SHA256SUMS").write_text(f"{self.sha}  {self.name}\n", encoding="utf-8")
        (self.package / "delivery.json").write_text(json.dumps(dict(
            commit=BUILT, tree="t", version=deliver.VERSION, archive=self.name, sha256=self.sha, finished="now")),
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
        self.assertEqual(command[3:7], [f"v{deliver.VERSION}", *(str(self.package / name) for name in
                                       (self.name, "SHA256SUMS", "bom.cdx.json"))])
        self.assertEqual(command[command.index("--target") + 1], BUILT)
        self.assertIn("--prerelease", command)
        notes = command[command.index("--notes") + 1]
        self.assertIn(self.sha, notes)
        self.assertNotIn(str(self.root), notes)
        for draft in (False, True):
            github = GitHub([dict(tagName=f"v{deliver.VERSION}", isDraft=draft)])
            self.assertFalse(self.publish(github)[0])
            self.assertEqual(github.created, [])

    def test_what_stops_a_release(self):
        for reason, github, main in (("no package", GitHub(), "3" * 40), ("no main", GitHub(), None),
                                     ("no listing", GitHub(listing=1), MAIN), ("other history", GitHub(ancestor=1), MAIN)):
            with self.subTest(reason):
                self.assertFalse(self.publish(github, main)[0])
                self.assertEqual(github.created, [])
        (self.package / self.name).write_bytes(b"changed")
        github = GitHub()
        self.assertFalse(self.publish(github)[0])
        self.assertEqual(github.created, [])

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
