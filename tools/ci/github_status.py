"""Read and post the commit statuses of the local CI.

The repository is public, so descriptions come from the fixed vocabulary below and never carry a path or a name.
"""
import json
import re

import commands
import github_account

CONTEXTS = {"fast": "AL local CI (fast)", "full": "AL local CI (full)"}
STEPS = ("private data", "tools and mockups", "Windows programs", "document links",
         "Native AOT and Windows regression", "package delivery")
RUNNING = "running on the build machine"
RETRYING = "running on the build machine again"
REUSED = "passed earlier for the same tree"
BUSY = "the build machine is busy, will try again"
UNFINISHED = "did not finish on the build machine, will try again"
GAVE_UP = "did not finish on the build machine twice"
LIMIT = 140
PRIVATE = re.compile(r"\\|\b[A-Za-z]:(?!\s)|/users/", re.IGNORECASE)
REMOTE = re.compile(r"(?:https://(?:[^/@]+@)?|ssh://git@|git@)github\.com(?::443)?[/:]"
                    r"([A-Za-z0-9][A-Za-z0-9-]*)/([A-Za-z0-9._-]+?)(?:\.git)?/?")


def passed(seconds):
    return f"passed in {int(seconds)} s"


def failed(steps):
    """Name the failed steps that belong to the vocabulary, as many as fit."""
    names = [name for name in steps if name in STEPS]
    while names and len("failed: " + ", ".join(names)) > LIMIT:
        names.pop()
    return "failed: " + ", ".join(names) if names else "failed"


def check(description):
    if PRIVATE.search(description):
        raise ValueError("the description looks like it holds a path")
    if len(description) > LIMIT:
        raise ValueError(f"the description is longer than {LIMIT} characters")


def repository(url):
    """Return owner/name for a github.com remote, otherwise None."""
    found = REMOTE.fullmatch(url.strip())
    return "/".join(found.groups()) if found else None


def post(slug, sha, state, mode, description, run=commands.run):
    try:
        check(description)
    except ValueError as error:
        print(f"Status not posted: {error}.")
        return False
    done = github_account.write(slug, ["gh", "api", "--method", "POST", f"repos/{slug}/statuses/{sha}",
                                       "-f", f"state={state}", "-f", f"context={CONTEXTS[mode]}",
                                       "-f", f"description={description}"], run)
    if done.code:
        print(f"Status not posted for {sha[:8]}: gh ended with exit {done.code}.")
    return not done.code


def read(slug, sha, run=commands.run):
    """Return the latest status of each context, or None when GitHub cannot be asked."""
    done = run(["gh", "api", f"repos/{slug}/commits/{sha}/status?per_page=100"])
    try:
        if done.code:
            return None
        return {status["context"]: status for status in json.loads(done.output)["statuses"]}
    except (ValueError, KeyError, TypeError):
        return None
