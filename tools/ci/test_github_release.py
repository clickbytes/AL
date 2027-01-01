import contextlib
from dataclasses import replace
import hashlib
import io
import json
import unittest
import zipfile

import candidate
import deliver
import github_release
import github_status
import results
from commands import Result
from scratch import folder

MAIN, BUILT, TREE, VERSION = "1" * 40, "2" * 40, "3" * 40, "1.2.3-preview.4"


class GitHub:
    def __init__(self, releases=(), tag="", creation=0, **failing):
        """`failing` holds the exit code of a git command or of the listing."""
        self.releases, self.tag, self.creation, self.failing = list(releases), tag, creation, failing
        self.created, self.active, self.drafts = [], "me", []
        self.main, self.tree, self.state = MAIN, TREE, "success"
        self.calls = []

    def __call__(self, arguments, cwd=None, log=None):
        self.calls.append(arguments)
        if arguments[0] == "git":
            command = arguments[5].replace("-", "_")
            output = {"remote": "https://github.com/o/r.git", "rev_parse": self.tree,
                      "ls_remote": (f"{self.main}\trefs/heads/main" if arguments[-1] == "refs/heads/main"
                                    else self.tag)}
            return Result(self.failing.get(command, 0), output.get(command, ""))
        if arguments[1] == "api":
            return Result(self.failing.get("status", 0), json.dumps(dict(statuses=[
                dict(context=github_status.CONTEXTS["full"], state=self.state)])))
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


def preview(folder, name, wrong_pins=False):
    def sha(data):
        return hashlib.sha256(data).hexdigest()

    def hashes(value):
        return [dict(alg="SHA-256", content=value)]

    payload = {p: p.encode() for p in candidate.IMAGES}
    lines = [f"{sha(data)} {path}" for path, data in payload.items()]
    payload["session.images"] = ("bad" if wrong_pins else "\n".join(lines)).encode()
    manifest = json.dumps(dict(packageVersion=VERSION, sourceCommit=BUILT, runtimeIdentifier="win-x64",
                               distribution="public-preview", files={p: sha(b) for p, b in payload.items()})).encode()
    (folder / "release-manifest.json").write_bytes(manifest)
    entries = {"app/" + p: b for p, b in payload.items()}
    entries.update({"README.md": b"guide", "release-manifest.json": manifest})
    with zipfile.ZipFile(folder / name, "w") as archive:
        for path, data in entries.items():
            archive.writestr(path, data)
    digest = candidate.digest(folder / name)
    app = dict(type="application", name="AL's Terminal", version=VERSION, hashes=hashes(digest))
    bom = dict(bomFormat="CycloneDX", metadata=dict(component=app, properties=[
        dict(name="AL:sourceCommit", value=BUILT)]), components=[
        dict(type="file", name=p, hashes=hashes(sha(b))) for p, b in entries.items()])
    (folder / "bom.cdx.json").write_bytes(json.dumps(bom).encode())
    return digest


class GithubReleaseChecks(unittest.TestCase):
    def setUp(self):
        self.root = folder(self)
        self.package = deliver.folder(self.root, BUILT)
        self.package.mkdir(parents=True)
        (self.root / "ci.lock").touch()
        self.name = f"AL-{VERSION}-win-x64.zip"
        self.sha = preview(self.package, self.name)
        (self.package / "SHA256SUMS").write_text(f"{self.sha}  {self.name}\n", encoding="utf-8")
        (self.package / "delivery.json").write_text(json.dumps(dict(
            commit=BUILT, tree=TREE, version=VERSION, archive=self.name, sha256=self.sha,
            bomSha256=candidate.digest(self.package / "bom.cdx.json"), finished="now")),
            encoding="utf-8")
        results.record(self.root, dict(commit=BUILT, tree=TREE, mode="full", passed=True, delivered=True))
        deliver.mark_main(self.root, MAIN, dict(commit=BUILT, tree=TREE))
        self.approval = github_release.Approval(MAIN, BUILT, TREE, self.sha)

    def publish(self, github, main=MAIN, *, approval=None):
        output = io.StringIO()
        with contextlib.redirect_stdout(output):
            identity = approval or replace(self.approval, main=main)
            done = github_release.release(self.root, "o/r", identity, self.root, github, publish=True)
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
        for reason, github, main in (("no package", GitHub(), "3" * 40), ("no main", GitHub(), ""),
                                     ("no listing", GitHub(listing=1), MAIN), ("other history", GitHub(merge_base=1), MAIN),
                                     ("no tags", GitHub(ls_remote=1), MAIN), ("a tag", GitHub(tag="4\trefs/tags/v"), MAIN),
                                     ("other tools", GitHub(diff=1), MAIN)):
            with self.subTest(reason):
                self.assertFalse(self.publish(github, main)[0])
                self.assertEqual(github.created, [])
        for file in ("SHA256SUMS", self.name, "release-manifest.json", "bom.cdx.json"):
            original = (self.package / file).read_bytes()
            (self.package / file).write_bytes(b"changed")
            github = GitHub()
            self.assertFalse(self.publish(github)[0])
            self.assertEqual(github.created, [])
            (self.package / file).write_bytes(original)
        self.assertTrue(self.publish(GitHub())[0])

    def test_replacing_the_bom_and_its_receipt_still_checks_the_actual_zip(self):
        path = self.package / "bom.cdx.json"
        original = path.read_bytes()
        receipt = self.package / "delivery.json"
        for case in ("commit", "zip", "file", "missing", "duplicate", "malformed"):
            with self.subTest(case=case):
                data = json.loads(original)
                if case == "commit":
                    data["metadata"]["properties"][0]["value"] = MAIN
                elif case == "zip":
                    data["metadata"]["component"]["hashes"][0]["content"] = "0" * 64
                elif case == "file":
                    data["components"][0]["hashes"][0]["content"] = "0" * 64
                elif case == "missing":
                    data["components"].pop()
                elif case == "duplicate":
                    data["components"].append(data["components"][0])
                else:
                    data = None
                path.write_bytes(json.dumps(data).encode())
                record = json.loads(receipt.read_bytes())
                record["bomSha256"] = candidate.digest(path)
                receipt.write_bytes(json.dumps(record).encode())
                github = GitHub()
                self.assertFalse(self.publish(github)[0])
                self.assertEqual(github.created, [])

    def test_bad_image_pins_fail_even_with_consistent_file_hashes(self):
        record = json.loads((self.package / "delivery.json").read_bytes())
        record["sha256"] = preview(self.package, self.name, wrong_pins=True)
        record["bomSha256"] = candidate.digest(self.package / "bom.cdx.json")
        (self.package / "SHA256SUMS").write_text(f"{record['sha256']}  {self.name}\n")
        with self.assertRaisesRegex(ValueError, "pins"):
            candidate.verify(self.package, record)

    def test_every_reviewed_identifier_must_match(self):
        for key in ("main", "commit", "tree", "sha256"):
            for value in ("", "f" * len(getattr(self.approval, key))):
                with self.subTest(key=key, value=value):
                    github = GitHub()
                    approval = replace(self.approval, **{key: value})
                    self.assertFalse(self.publish(github, approval=approval)[0])
                    self.assertEqual(github.calls, [])

    def test_moved_main_wrong_tree_or_missing_green_status_refuses_publication(self):
        for key, value in (("main", BUILT), ("tree", MAIN), ("state", "pending"), ("state", "failure")):
            with self.subTest(key=key):
                github = GitHub()
                setattr(github, key, value)
                self.assertFalse(self.publish(github)[0])
                self.assertEqual(github.created, [])
        self.assertFalse(self.publish(GitHub(status=1))[0])

    def test_the_delivery_must_still_correspond_to_the_passed_receipt(self):
        for file in (results.path(self.root, TREE, "full"), self.package / "delivery.json"):
            original = file.read_text()
            for data in ({"commit": MAIN}, {"tree": "different"}, {"tree": None},
                         {"passed": False} if file.name.endswith("-full.json") else {"archive": "../AL.zip"}):
                with self.subTest(file=file.name, data=data):
                    file.write_text(json.dumps({**json.loads(original), **data}))
                    github = GitHub()
                    self.assertFalse(self.publish(github)[0])
                    self.assertEqual(github.created, [])
            file.write_text(original)
        (self.package / "bom.cdx.json").unlink()
        self.assertFalse(self.publish(GitHub())[0])

    def test_cli_checks_by_default_and_requires_explicit_publication(self):
        args = ["--root", str(self.root), "--main", MAIN, "--commit", BUILT, "--tree", TREE, "--sha256", self.sha]
        github = GitHub()
        with contextlib.redirect_stdout(io.StringIO()) as output:
            self.assertEqual(github_release.main(args, github), 0)
            self.assertIn("would publish", output.getvalue())
            self.assertFalse(any("switch" in call or "create" in call for call in github.calls))
            self.assertEqual(github_release.main([*args, "--publish"], github), 0)
            self.assertEqual(len(github.created), 1)
            (self.root / "ci.lock").unlink()
            self.assertEqual(github_release.main([*args, "--publish"], github), 1)
            self.assertEqual(len(github.created), 1)

    def test_a_refused_upload_fails(self):
        done, output = self.publish(GitHub(creation=1))
        self.assertFalse(done)
        self.assertIn("not published", output)


if __name__ == "__main__":
    unittest.main()
