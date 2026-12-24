"""Publish the verified package of main as a prerelease on GitHub, once for each version.

The version is the one that the packaged programs carry. When its release or tag exists, nothing is published, so a
new release starts with a commit that raises the version, and a withdrawn one does not return.
"""
import hashlib
import json

import commands
import deliver
import github_account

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


def package(root, main):
    """The record and folder of the package of `main`, or None when this commit has no delivery."""
    marked = deliver.marked_main(root)
    if not marked or marked["main"] != main:
        return None
    record = deliver.read(root, marked["commit"])
    return (record, deliver.folder(root, marked["commit"])) if record else None


def changed(record, folder):
    """Whether the archive no longer is the one that was verified."""
    try:
        with (folder / record["archive"]).open("rb") as stream:
            found = hashlib.file_digest(stream, "sha256").hexdigest()
        listed = (folder / "SHA256SUMS").read_text(encoding="utf-8").split()
    except OSError:
        return True
    return found != record["sha256"] or listed != [record["sha256"], record["archive"]]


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


def publish(root, slug, main, repository, run=commands.run, dry_run=False):
    """Return True when this call published a release."""
    found = package(root, main) if main else None
    if not found:
        return False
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
    if dry_run:
        print(f"would publish {tag} from {commit[:8]}")
        return False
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
