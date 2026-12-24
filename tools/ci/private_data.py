"""Look for private data in commits that no remote has yet. The repository is public.

Every outgoing commit is read, not only the final state: a line removed later is still published.
Findings name the commit, file and rule, never the text.
"""
import argparse
from pathlib import Path
import re
import subprocess
import sys


COMMIT = re.compile("\0[0-9a-f]{40}")


def rules(user, email):
    found = {
        "private key": r"-----BEGIN [A-Z ]*PRIVATE KEY-----",
        "GitHub token": r"\b(?:gh[pousr]_[A-Za-z0-9]{30,}|github_pat_[A-Za-z0-9_]{30,})",
        "API key": r"\bsk-[A-Za-z0-9_-]{24,}",
        "AWS key": r"\bAKIA[0-9A-Z]{16}\b",
        "web token": r"\beyJ[A-Za-z0-9_-]{16,}\.eyJ[A-Za-z0-9_-]{16,}\.",
    }
    if user:
        found["user folder"] = r"(?i)\b(?:users|home)[\\/]+" + re.escape(user) + r"(?![A-Za-z0-9])"
    if email:
        found["e-mail address"] = "(?i)" + re.escape(email)
    return {name: re.compile(pattern) for name, pattern in found.items()}


def scan(lines, checks):
    """Read the `git log -p` text of `outgoing`. Return findings without the matched text.

    A NUL starts each commit, and a line with one NUL ends its message, so that no message passes for a patch.
    Only a file header names a path: in a hunk, "+++ " is an added line that begins with "++ ".
    """
    commit, path, part, found = "", "commit message", "message", []
    for line in lines:
        if COMMIT.fullmatch(line):
            commit, path, part = line[1:9], "commit message", "message"
            continue
        if line == "\0":
            part = "patch"
            continue
        # UTF-16 text has a NUL beside every ordinary character.
        line = line.replace("\0", "")
        if part != "message":
            if line.startswith("diff --git "):
                part = "header"
            elif line.startswith("@@"):
                part = "hunk"
            elif part == "header" and line.startswith("+++ "):
                path = line[4:].removeprefix("b/")
            if part != "hunk" or not line.startswith("+"):
                continue
        for name, pattern in checks.items():
            if pattern.search(line) and (commit, path, name) not in found:
                found.append((commit, path, name))
    return found


def git(repository, *arguments):
    """Return the exit code, output and errors. Text mode would turn a lone CR into a line break."""
    result = subprocess.run(["git", "-c", "safe.directory=*", "-C", str(repository), *arguments], capture_output=True)
    return result.returncode, *(part.decode("utf-8", "replace") for part in (result.stdout, result.stderr))


def outgoing(repository, commit):
    code, output, error = git(repository, "log", "-p", "--text", "-U0", "--no-color", "--no-ext-diff", "--diff-merges=first-parent",
                              "--format=%x00%H%n%B%n%x00", commit, "--not", "--remotes")
    if code:
        raise RuntimeError(error.strip())
    return output.split("\n")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("repository", type=Path)
    parser.add_argument("commit")
    options = parser.parse_args()
    email = git(options.repository, "config", "user.email")[1].strip()
    lines = outgoing(options.repository, options.commit)
    found = scan(lines, rules(Path.home().name, email))
    for commit, path, name in found:
        print(f"{commit} {path}: {name}")
    print(f"{sum(bool(COMMIT.fullmatch(line)) for line in lines)} outgoing commits, {len(found)} findings")
    return 1 if found else 0


if __name__ == "__main__":
    sys.exit(main())
