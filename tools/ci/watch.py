"""Test main and same-repository pull requests, keep the local delivery and report commit statuses.

A pull request from a fork is never tested: that would run a stranger's code on this machine.
"""
import argparse
import datetime
import json
from pathlib import Path
import subprocess
import sys
import traceback

import commands
import deliver
import github_status
import results

REPOSITORY = Path(__file__).resolve().parents[2]
STALE = datetime.timedelta(hours=2)
BUSY = "Another CI run is using this folder"
LOG_LIMIT = 1024 * 1024


def now():
    return datetime.datetime.now(datetime.timezone.utc)


def time(text):
    return datetime.datetime.fromisoformat(text.replace("Z", "+00:00"))


def default_root(run):
    """ci.ps1 owns the default folder."""
    # The answer is written as UTF-8 bytes: redirected text would be in the OEM code page, which replaces letters.
    script = str(REPOSITORY / "ci.ps1").replace("'", "''")
    done = run(["pwsh", "-NoProfile", "-Command",
                f"$bytes = [Text.Encoding]::UTF8.GetBytes([string](& '{script}' -ShowRoot)); "
                "[Console]::OpenStandardOutput().Write($bytes, 0, $bytes.Length)"])
    if done.code:
        raise RuntimeError("ci.ps1 -ShowRoot failed: " + (done.output + done.error).strip())
    return Path(done.output.strip())


def busy(root):
    """Whether a CI run holds the folder. Creates nothing."""
    try:
        with open(Path(root) / "ci.lock", "r+b"):
            return False
    except FileNotFoundError:
        return False
    except PermissionError:
        return True


def main_commit(run, dry_run):
    if dry_run:
        # Asks the remote and writes nothing, unlike a fetch.
        done = commands.git(run, REPOSITORY, "ls-remote", "origin", "refs/heads/main")
    else:
        done = commands.git(run, REPOSITORY, "rev-parse", "--verify", "origin/main^{commit}")
    words = done.output.split()
    return words[0] if not done.code and words else None


def follow(root, main, run):
    """Bring the watcher's own checkout to main, so that its tools are current. Return True when it moved."""
    # schedule.ps1 creates it. Any other checkout belongs to a person.
    if not main or REPOSITORY != (Path(root) / "watcher").resolve():
        return False
    if commands.git(run, REPOSITORY, "rev-parse", "HEAD").output.strip() == main:
        return False
    if commands.git(run, REPOSITORY, "status", "--porcelain", "--untracked-files=no").output.strip():
        print("This checkout has changes and stays on its commit.")
        return False
    return not commands.git(run, REPOSITORY, "checkout", "--detach", main).code


def targets(main, slug, run):
    """Return (commit, mode, name) for main and for each pull request head that is in this repository."""
    found = [(main, "full", "main")] if main else []
    done = run(["gh", "pr", "list", "--repo", slug, "--state", "open", "--limit", "100",
                "--json", "number,headRefOid,isCrossRepository"])
    try:
        requests = None if done.code else json.loads(done.output)
    except ValueError:
        requests = None
    if requests is None:
        print("Open pull requests could not be listed.")
        return found
    for request in requests:
        sha = request.get("headRefOid", "")
        # Anything but a clear "no" counts as a fork.
        if request.get("isCrossRepository") is not False or not deliver.COMMIT.fullmatch(sha):
            continue
        if sha not in (commit for commit, _, _ in found):
            found.append((sha, "fast", f"pull request {request['number']}"))
    return found


def needed(statuses, mode, at, again=False):
    """Whether no status settles this mode. A full result also settles a fast request.

    With `again`, a failure does not settle it, so the commit is tested once more.
    """
    for each in results.MODES[results.MODES.index(mode):]:
        status = statuses.get(github_status.CONTEXTS[each])
        if not status:
            continue
        if status["state"] == "success" or status["state"] == "failure" and not again:
            return False
        if status["state"] == "pending" and at - time(status["updated_at"]) < STALE:
            return False
    return True


def stopped(statuses, mode):
    """How many runs of this mode in a row ended without a result: 0, 1 or 2. Ask only when a run is needed."""
    status = statuses.get(github_status.CONTEXTS[mode]) or {}
    state, description = status.get("state"), status.get("description")
    if state == "pending":
        # It is stale, or no run would be needed: something outside stopped that run.
        return 2 if description == github_status.RETRYING else 1
    return int(state == "error" and description == github_status.UNFINISHED)


def verdict(root, tree, mode, code, started):
    """Return (state, description, result) from what the run left behind."""
    own = results.read(results.path(root, tree, mode))
    fresh = own if own and time(own["finished"]) >= started else None
    if code:
        if fresh and not fresh["passed"]:
            names = [step["name"] for step in fresh["steps"] if not step["passed"]]
            return "failure", github_status.failed(names), fresh
        return "error", github_status.UNFINISHED, None
    if fresh and fresh["passed"]:
        return "success", github_status.passed(fresh["seconds"]), fresh
    # Reused: main needs the result that was delivered.
    for result in results.candidates(root, tree, mode):
        if result["passed"] and (mode == "fast" or result["delivered"] and deliver.read(root, result["commit"])):
            return "success", github_status.REUSED, result
    return "error", github_status.UNFINISHED, None


def check_commit(root, slug, sha, mode, run, last_try=False):
    """Test one commit and post the outcome. Return False when the pass must end.

    With `last_try`, a run that does not finish is posted as failed.
    """
    tree = commands.git(run, REPOSITORY, "rev-parse", "--verify", sha + "^{tree}")
    if tree.code:
        print(f"{sha[:8]} is not in this clone.")
        return True
    # Without a pending status the outcome could not be posted either, and every pass would build again.
    running = github_status.RETRYING if last_try else github_status.RUNNING
    if not github_status.post(slug, sha, "pending", mode, running, run):
        return True
    started = now()
    arguments = ["pwsh", "-NoProfile", "-File", str(REPOSITORY / "ci.ps1"), "-Commit", sha, "-Root", str(root), "-Reuse"]
    if mode == "full":
        arguments += ["-Full", "-Deliver"]
    done = run(arguments, cwd=str(REPOSITORY), log=Path(root) / "watch-ci.log")
    print(done.output.rstrip())
    if done.code and BUSY in done.output:
        # A status cannot be deleted, so replace the pending one by one that the next pass ignores.
        github_status.post(slug, sha, "error", mode, github_status.BUSY, run)
        return False
    state, description, result = verdict(root, tree.output.strip(), mode, done.code, started)
    if state == "error" and last_try:
        # Otherwise a run that always stops would build on every pass.
        state, description = "failure", github_status.GAVE_UP
    if state == "success" and mode == "full":
        deliver.mark_main(root, sha, result)
    github_status.post(slug, sha, state, mode, description, run)
    return True


def watch(root, dry_run=False, run=commands.run, again=False):
    """Return the exit code, or None when the tools of this checkout changed and the pass must start again."""
    if not dry_run:
        done = commands.git(run, REPOSITORY, "fetch", "origin", "--prune")
        if done.code:
            print(f"git fetch failed with exit {done.code}.")
            return 0
        if follow(root, main_commit(run, dry_run), run):
            return None
    url = commands.git(run, REPOSITORY, "remote", "get-url", "origin")
    slug = github_status.repository(url.output)
    if not slug:
        print("The remote origin is not a github.com repository.")
        return 0
    main = main_commit(run, dry_run)
    for sha, mode, name in targets(main, slug, run):
        statuses = github_status.read(slug, sha, run)
        if statuses is None:
            print(f"{name}: the statuses of {sha[:8]} could not be read.")
            continue
        if not needed(statuses, mode, now(), again):
            if dry_run:
                print(f"{name}: {sha[:8]} already has a status, nothing to do")
            continue
        before = stopped(statuses, mode)
        if before == 2:
            # The second run was stopped from outside as well, so no third one starts.
            if dry_run:
                print(f"{name}: would post that {sha[:8]} did not finish twice")
            else:
                github_status.post(slug, sha, "failure", mode, github_status.GAVE_UP, run)
            continue
        if dry_run:
            delivery = " with delivery" if mode == "full" else ""
            print(f"{name}: would test {sha[:8]} ({mode}{delivery}) and post '{github_status.CONTEXTS[mode]}': "
                  "pending, then success or failure")
            continue
        if busy(root):
            break
        root.mkdir(parents=True, exist_ok=True)
        if not check_commit(root, slug, sha, mode, run, last_try=before == 1):
            break
    return 0


def open_log(file):
    """Append to the log, and start it again when it has passed the limit."""
    file.parent.mkdir(parents=True, exist_ok=True)
    large = file.exists() and file.stat().st_size > LOG_LIMIT
    return open(file, "w" if large else "a", encoding="utf-8", errors="replace", buffering=1)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    # A task following main must fail at argument parsing if it ever checks out a watcher that auto-publishes.
    parser.add_argument("--status-only", action="store_true", help="require a reporting-only watcher on restart")
    parser.add_argument("--root", type=Path, help="the CI folder; by default the one of ci.ps1")
    parser.add_argument("--dry-run", action="store_true", help="say what would be done and change nothing")
    parser.add_argument("--log", action="store_true", help="append the output to watch.log in the CI folder")
    parser.add_argument("--again", action="store_true", help="also test the commits whose last status is a failure")
    options = parser.parse_args()
    root = options.root or default_root(commands.run)
    if options.log and not options.dry_run:
        sys.stdout = sys.stderr = open_log(root / "watch.log")
        print(f"--- {now():%Y-%m-%d %H:%M:%S} UTC")
    try:
        code = watch(root.resolve(), options.dry_run, again=options.again)
        if code is None:
            print("Moved to the current main.")
            arguments = sys.orig_argv[1:] if options.status_only else [*sys.orig_argv[1:], "--status-only"]
            code = subprocess.run([sys.executable, *arguments], stdin=subprocess.DEVNULL).returncode
        return code
    except Exception:
        traceback.print_exc()
        return 1


if __name__ == "__main__":
    sys.exit(main())
