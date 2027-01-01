"""Check one reviewed delivery. Only --publish creates a GitHub prerelease.

The version is the one that the packaged programs carry. When its release or tag exists, nothing is published, so a
new release starts with a commit that raises the version, and a withdrawn one does not return.
"""
import argparse
from dataclasses import dataclass
import hashlib
import json
from pathlib import Path
import re
import sys

import commands
import deliver
import github_account
import github_status
import results

FILES = ("SHA256SUMS", "bom.cdx.json")
NOTES = """Preview of AL's Terminal for Windows x64.

1. Download `{archive}` and extract the whole ZIP into a new folder.
2. Open `app/AL.Desktop.exe`. Keep the `app` folder together.

The programs are not signed, so Windows may show a warning before the first start. Compare the file with the checksum \
before you open it: `Get-FileHash {archive}`

SHA-256: `{sha256}`

The package was built from `{commit}` after the full local CI passed: every test program in Debug and Release, the \
Native AOT publication and the Windows probes on the packaged programs. Not tested yet: installation on a clean \
machine, a Windows restart, and monitors with different scales.

Third-party notices are in `app/licenses`, and `bom.cdx.json` lists the components. \
[Workspace guide](https://github.com/{slug}/blob/{commit}/docs/guides/workspace.md) · \
[Report a problem](https://github.com/{slug}/issues)
"""


@dataclass(frozen=True)
class Approval:
    main: str
    commit: str
    tree: str
    sha256: str

    def valid(self):
        return (all(deliver.COMMIT.fullmatch(value) for value in (self.main, self.commit, self.tree))
                and re.fullmatch("[0-9a-f]{64}", self.sha256) is not None)


def package(root, approval):
    """Match the reviewed identities against the watcher, the full CI receipt and the delivery."""
    if not approval.valid():
        return None
    marked = deliver.marked_main(root)
    if not marked or any(marked.get(key) != value for key, value in vars(approval).items()):
        return None
    receipt = results.read(results.path(root, approval.tree, "full"))
    if (not isinstance(receipt, dict) or receipt.get("passed") is not True or receipt.get("delivered") is not True
            or receipt.get("mode") != "full" or receipt.get("tree") != approval.tree
            or receipt.get("commit") != approval.commit):
        return None
    record = deliver.read(root, approval.commit)
    if not isinstance(record, dict) or any(record.get(key) != marked[key] for key in ("commit", "tree", "sha256")):
        return None
    version = record.get("version")
    if (not isinstance(version, str) or not re.fullmatch(r"[0-9][0-9A-Za-z.+-]*", version)
            or record.get("archive") != f"AL-{version}-win-x64.zip"):
        return None
    return record, deliver.folder(root, approval.commit)


def verified_main(approval, slug, repository, run):
    remote = commands.git(run, repository, "ls-remote", "origin", "refs/heads/main")
    if remote.code or remote.output.split() != [approval.main, "refs/heads/main"]:
        return False
    for sha in {approval.main, approval.commit}:
        tree = commands.git(run, repository, "rev-parse", "--verify", sha + "^{tree}")
        if tree.code or tree.output.strip() != approval.tree:
            return False
    statuses = github_status.read(slug, approval.main, run)
    return bool(statuses and statuses.get(github_status.CONTEXTS["full"], {}).get("state") == "success")


def changed(record, folder):
    """Whether the archive no longer is the one that was verified."""
    try:
        with (folder / record["archive"]).open("rb") as stream:
            found = hashlib.file_digest(stream, "sha256").hexdigest()
        listed = (folder / "SHA256SUMS").read_text(encoding="utf-8").split()
    except (OSError, UnicodeError):
        return True
    return (found != record["sha256"] or listed != [record["sha256"], record["archive"]]
            or not (folder / "bom.cdx.json").is_file())


def releases(slug, run):
    """Return whether each tag is a draft, or None when GitHub cannot be asked."""
    done = run(["gh", "release", "list", "--repo", slug, "--limit", "200", "--json", "tagName,isDraft"])
    try:
        return None if done.code else {item["tagName"]: item["isDraft"] for item in json.loads(done.output)}
    except (ValueError, KeyError, TypeError):
        return None


def free(tag, known):
    """Whether no release has this tag. A draft is named, because only a person can remove it."""
    if known is None:
        print("The releases could not be listed.")
    elif known.get(tag):
        print(f"{tag} is a draft on GitHub, as a stopped upload leaves it. Delete it there to try again.")
    return known is not None and tag not in known


def release(root, slug, approval, repository, run=commands.run, *, publish=False):
    """Return True when all checks and, if requested, publication succeeded."""
    found = package(root, approval)
    if not found:
        print("The approved delivery does not match the main marker and a passing full CI receipt.")
        return False
    if not verified_main(approval, slug, repository, run):
        print("The current main, source trees or GitHub CI status could not be verified.")
        return False
    main = approval.main
    record, folder = found
    tag, commit = "v" + record["version"], record["commit"]
    if not free(tag, releases(slug, run)):
        return False
    # GitHub ignores the target of a release whose tag exists, so the release would name another commit.
    tagged = commands.git(run, repository, "ls-remote", "origin", f"refs/tags/{tag}")
    if tagged.code or tagged.output.strip():
        print(f"{tag} not published: " + ("the tags could not be read." if tagged.code else "its tag exists already."))
        return False
    # The checks came from this checkout.
    if commands.git(run, repository, "diff", "--quiet", main, "--", "ci.ps1", "tools/ci").code:
        print(f"{tag} not published: the CI tools of this checkout are not those of main.")
        return False
    # The notes and the package name the commit that was built, so it has to be reachable from main.
    if commands.git(run, repository, "merge-base", "--is-ancestor", commit, main).code:
        print(f"{tag} not published: {commit[:8]} is not part of main.")
        return False
    if changed(record, folder):
        print(f"{tag} not published: the package is not the one that was verified.")
        return False
    if not publish:
        print(f"would publish {tag} from {commit} at {main} with SHA-256 {approval.sha256}")
        return True
    # GitHub shows drafts only to an account that may write.
    if not free(tag, releases(slug, lambda arguments: github_account.write(slug, arguments, run))):
        return False
    notes = NOTES.format(archive=record["archive"], sha256=record["sha256"], commit=commit, slug=slug)
    # gh publishes the release only after every file is uploaded. GitHub adds the changes since the previous release.
    # The tag names main, which has the tree that was built, so that they include the pull request merged last.
    files = [str(folder / name) for name in (record["archive"], *FILES)]
    done = github_account.write(slug, ["gh", "release", "create", tag, *files, "--repo", slug, "--target", main,
                                       "--title", f"AL's Terminal {record['version']}", "--notes", notes,
                                       "--generate-notes", "--prerelease"], run)
    print(f"{tag} published." if not done.code else f"{tag} not published: gh ended with exit {done.code}.")
    return not done.code


def main(argv=None, run=commands.run):
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    parser.add_argument("--root", type=Path, required=True, help="CI folder containing delivered/main.json")
    parser.add_argument("--main", required=True, help="reviewed main SHA to tag")
    parser.add_argument("--commit", required=True, help="reviewed commit built by CI")
    parser.add_argument("--tree", required=True, help="reviewed source tree SHA")
    parser.add_argument("--sha256", required=True, help="reviewed ZIP SHA-256")
    parser.add_argument("--publish", action="store_true", help="create the prerelease after all checks pass")
    options = parser.parse_args(argv)
    repository = Path(__file__).resolve().parents[2]
    remote = commands.git(run, repository, "remote", "get-url", "origin")
    slug = github_status.repository(remote.output)
    if remote.code or not slug:
        print("Cannot identify the GitHub repository.")
        return 1
    approval = Approval(options.main, options.commit, options.tree, options.sha256)
    try:
        # ci.ps1 needs exclusive access to this file to replace or prune a delivery on Windows.
        with (options.root / "ci.lock").open("rb"):
            return 0 if release(options.root, slug, approval, repository, run, publish=options.publish) else 1
    except OSError as error:
        print(f"CI folder unavailable: {error.strerror}")
        return 1


if __name__ == "__main__":
    sys.exit(main())
