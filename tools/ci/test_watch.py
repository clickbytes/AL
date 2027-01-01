import contextlib
import ctypes
import datetime
import hashlib
import io
import json
import os
from pathlib import Path
import unittest
from unittest import mock

import commands
import deliver
import github_status
import results
import watch
from commands import Result
from scratch import folder

MAIN, HEAD, FORK = "1" * 40, "2" * 40, "3" * 40
FAST, FULL = "AL local CI (fast)", "AL local CI (full)"
ARCHIVE = hashlib.sha256(b"archive").hexdigest()
AT = datetime.datetime(2026, 1, 1, 12, tzinfo=datetime.timezone.utc)


def request(number, sha, fork):
    return dict(number=number, headRefOid=sha, isCrossRepository=fork)


class World:
    """Stands in for git, gh and ci.ps1."""

    def __init__(self, root, requests=(), statuses=None, ci=None):
        self.root, self.requests, self.statuses, self.ci = root, list(requests), statuses or {}, ci
        self.posted, self.built, self.calls, self.released = [], [], [], []

    def __call__(self, arguments, cwd=None, log=None):
        self.calls.append(arguments)
        program, words = arguments[0], " ".join(arguments)
        if program == "git":
            if "get-url" in words:
                return Result(0, "https://github.com/o/r.git\n")
            if "refs/tags/" in words:
                return Result(0, "")
            if "ls-remote" in words:
                return Result(0, f"{MAIN}\trefs/heads/main\n")
            if "origin/main" in words:
                return Result(0, MAIN + "\n")
            if words.endswith("^{tree}"):
                return Result(0, "t" + arguments[-1][:8] + "\n")
            return Result(0, "")
        if program == "gh" and arguments[1] == "auth":
            return Result(1, "")
        if program == "gh" and arguments[1] == "pr":
            return Result(0, json.dumps(self.requests))
        if program == "gh" and arguments[1] == "release":
            if arguments[2] == "create":
                self.released.append((arguments[3], arguments[arguments.index("--target") + 1]))
                return Result(0, "")
            return Result(0, json.dumps([dict(tagName=tag, isDraft=False) for tag, _ in self.released]))
        if program == "gh" and "POST" in arguments:
            fields = dict(item.split("=", 1) for item in arguments[6::2])
            sha = arguments[4].rsplit("/", 1)[1]
            self.posted.append((sha, fields["state"], fields["context"], fields["description"]))
            return Result(0, "{}")
        if program == "gh":
            sha = arguments[2].split("/")[4]
            return Result(0, json.dumps({"statuses": self.statuses.get(sha, [])}))
        sha = arguments[arguments.index("-Commit") + 1]
        self.built.append((sha, "-Full" in arguments, "-Deliver" in arguments))
        return self.ci(self, sha, "full" if "-Full" in arguments else "fast")


def finished(passed, built=None, old=False):
    """A ci.ps1 run that records a result. With `old`, it reuses one recorded earlier."""
    def run(world, sha, mode):
        commit = built or sha
        steps = [dict(name="Windows programs", passed=passed, seconds=1)]
        result = dict(commit=commit, tree="t" + sha[:8], mode=mode, passed=passed, steps=steps, seconds=42,
                      sdk="10", delivered=mode == "full" and passed)
        at = datetime.datetime(2000, 1, 1, tzinfo=datetime.timezone.utc) if old else None
        results.record(world.root, result, at)
        if result["delivered"]:
            kept = deliver.folder(world.root, commit)
            kept.mkdir(parents=True)
            (kept / "AL.zip").write_bytes(b"archive")
            (kept / "SHA256SUMS").write_text(f"{ARCHIVE}  AL.zip\n")
            (kept / "delivery.json").write_text(json.dumps(dict(
                version="1", commit=commit, archive="AL.zip", sha256=ARCHIVE)))
        return Result(0 if passed else 1, "output")
    return run


def status(context, state, age=datetime.timedelta(), description=""):
    at = datetime.datetime.now(datetime.timezone.utc) - age
    return dict(context=context, state=state, description=description, updated_at=at.strftime("%Y-%m-%dT%H:%M:%SZ"))


class WatchTests(unittest.TestCase):
    def setUp(self):
        self.root = folder(self)

    def pass_over(self, world, dry_run=False):
        output = io.StringIO()
        with contextlib.redirect_stdout(output):
            self.assertEqual(watch.watch(world.root, dry_run, world), 0)
        return output.getvalue()

    def test_forks_are_never_tested(self):
        world = World(self.root, [request(7, HEAD, False), request(8, FORK, True),
                                  dict(number=9, headRefOid="4" * 40), request(10, "--help", False)])
        found = watch.targets(MAIN, "o/r", world)
        self.assertEqual(found, [(MAIN, "full", "main"), (HEAD, "fast", "pull request 7")])

    def test_which_statuses_settle_a_target(self):
        now = datetime.datetime.now(datetime.timezone.utc)
        hours = datetime.timedelta(hours=3)
        for statuses, mode, expected in (
                ([], "fast", True), ([status(FAST, "success")], "fast", False),
                ([status(FAST, "failure")], "fast", False), ([status(FULL, "success")], "fast", False),
                ([status(FAST, "success")], "full", True), ([status(FAST, "error")], "fast", True),
                ([status(FAST, "pending")], "fast", False), ([status(FAST, "pending", hours)], "fast", True)):
            with self.subTest(statuses=statuses, mode=mode):
                self.assertEqual(watch.needed({s["context"]: s for s in statuses}, mode, now), expected)

    def test_main_is_delivered_and_a_pull_request_is_fast(self):
        world = World(self.root, [request(7, HEAD, False)], ci=finished(True))
        self.pass_over(world)
        self.assertEqual(world.built, [(MAIN, True, True), (HEAD, False, False)])
        self.assertEqual(world.posted, [
            (MAIN, "pending", FULL, "running on the build machine"), (MAIN, "success", FULL, "passed in 42 s"),
            (HEAD, "pending", FAST, "running on the build machine"), (HEAD, "success", FAST, "passed in 42 s")])
        data = json.loads((self.root / "delivered" / "main.json").read_text())
        self.assertEqual((data["main"], data["commit"], data["sha256"]), (MAIN, MAIN, ARCHIVE))
        self.assertEqual(Path(data["archive"]).name, "AL.zip")
        self.assertEqual(world.released, [])
        world.statuses[MAIN] = [status(FULL, "success")]
        self.pass_over(world)
        self.assertFalse(any("release" in call or "tag" in call or "push" in call for call in world.calls))
        self.assertEqual(world.released, [])

    def test_following_main_requires_a_reporting_only_watcher_even_from_a_manual_run(self):
        for extra in ([], ["--status-only"]):
            options = ["watch.py", "--root", str(self.root), *extra]
            with (self.subTest(extra=extra), mock.patch.object(watch.sys, "argv", options),
                  mock.patch.object(watch.sys, "orig_argv", ["python", "-B", *options]),
                  mock.patch.object(watch, "watch", return_value=None),
                  mock.patch.object(watch.subprocess, "run") as restart,
                  contextlib.redirect_stdout(io.StringIO())):
                restart.return_value.returncode = 2
                self.assertEqual(watch.main(), 2)
                self.assertEqual(restart.call_args.args[0].count("--status-only"), 1)

    def test_reused_result_names_the_built_commit(self):
        world = World(self.root, ci=finished(True, built=HEAD, old=True))
        self.pass_over(world)
        self.assertEqual(world.posted[-1], (MAIN, "success", FULL, "passed earlier for the same tree"))
        data = json.loads((self.root / "delivered" / "main.json").read_text())
        self.assertEqual((data["main"], data["commit"]), (MAIN, HEAD))

    def test_a_failing_commit_is_a_status(self):
        world = World(self.root, ci=finished(False))
        self.pass_over(world)
        self.assertEqual(world.posted[-1], (MAIN, "failure", FULL, "failed: Windows programs"))
        self.assertEqual(world.released, [])
        self.assertFalse((self.root / "delivered").exists())

    def test_a_run_without_a_result_is_tried_again(self):
        world = World(self.root, ci=lambda *_: Result(1, "CI STOPPED: no space"))
        self.pass_over(world)
        self.assertEqual(world.posted[-1][1], "error")

    def test_a_run_that_does_not_finish_twice_is_not_tried_a_third_time(self):
        stopped = lambda *_: Result(1, "CI STOPPED: no space")
        for before, state, description in (
                ("the build machine is busy, will try again", "error", github_status.UNFINISHED),
                (github_status.UNFINISHED, "failure", github_status.GAVE_UP)):
            with self.subTest(before=before):
                world = World(self.root, statuses={MAIN: [status(FULL, "error", description=before)]}, ci=stopped)
                self.pass_over(world)
                self.assertEqual(world.posted[-1], (MAIN, state, FULL, description))
        world = World(self.root, statuses={MAIN: [status(FULL, "failure", description=github_status.GAVE_UP)]}, ci=stopped)
        self.pass_over(world)
        self.assertEqual(world.built, [])

    def test_a_run_that_was_stopped_from_outside_twice_is_not_started_again(self):
        old = datetime.timedelta(hours=3)
        once = World(self.root, statuses={MAIN: [status(FULL, "pending", old, github_status.RUNNING)]},
                     ci=finished(True))
        self.pass_over(once)
        self.assertEqual([entry[1:] for entry in once.posted], [
            ("pending", FULL, github_status.RETRYING), ("success", FULL, "passed in 42 s")])
        twice = World(self.root, statuses={MAIN: [status(FULL, "pending", old, github_status.RETRYING)]},
                      ci=finished(True))
        self.assertIn("would post that 11111111 did not finish twice", self.pass_over(twice, dry_run=True))
        self.assertEqual(twice.posted, [])
        self.pass_over(twice)
        self.assertEqual((twice.posted, twice.built), ([(MAIN, "failure", FULL, github_status.GAVE_UP)], []))

    def test_again_tests_a_failed_commit_once_more(self):
        world = World(self.root, statuses={MAIN: [status(FULL, "failure")]}, ci=finished(True))
        output = io.StringIO()
        with contextlib.redirect_stdout(output):
            watch.watch(world.root, run=world, again=True)
        self.assertEqual(world.posted[-1], (MAIN, "success", FULL, "passed in 42 s"))
        passed = World(self.root, statuses={MAIN: [status(FULL, "success")]}, ci=finished(True))
        with contextlib.redirect_stdout(output):
            watch.watch(passed.root, run=passed, again=True)
        self.assertEqual(passed.built, [])

    def test_a_busy_folder_ends_the_pass_without_a_status(self):
        world = World(self.root, [request(7, HEAD, False)])
        with mock.patch.object(watch, "busy", return_value=True):
            self.assertEqual(self.pass_over(world), "")
        self.assertEqual((world.posted, world.built), ([], []))

    def test_a_run_that_started_meanwhile_leaves_no_pending_status(self):
        world = World(self.root, [request(7, HEAD, False)],
                      ci=lambda *_: Result(1, "CI STOPPED: Another CI run is using this folder."))
        self.pass_over(world)
        self.assertEqual([entry[:2] for entry in world.posted], [(MAIN, "pending"), (MAIN, "error")])
        self.assertEqual(len(world.built), 1)

    @unittest.skipUnless(os.name == "nt", "the lock is a Windows share mode")
    def test_busy_is_the_lock_of_another_run(self):
        self.assertFalse(watch.busy(self.root))
        self.assertEqual(list(self.root.iterdir()), [])
        # As ci.ps1 takes it: read and write access, shared with nobody, created when missing.
        kernel = ctypes.WinDLL("kernel32", use_last_error=True)
        kernel.CreateFileW.restype = ctypes.c_void_p
        kernel.CreateFileW.argtypes = [ctypes.c_wchar_p, ctypes.c_uint32, ctypes.c_uint32, ctypes.c_void_p,
                                       ctypes.c_uint32, ctypes.c_uint32, ctypes.c_void_p]
        kernel.CloseHandle.argtypes = [ctypes.c_void_p]
        lock = kernel.CreateFileW(str(self.root / "ci.lock"), 0xC0000000, 0, None, 4, 0, None)
        self.assertNotIn(lock, (None, ctypes.c_void_p(-1).value))
        try:
            self.assertTrue(watch.busy(self.root))
        finally:
            kernel.CloseHandle(lock)
        self.assertFalse(watch.busy(self.root))

    def test_the_default_root_keeps_polish_letters(self):
        chosen = str(self.root / "zażółć-Łódź")
        with mock.patch.dict(os.environ, AL_CI_ROOT=chosen):
            self.assertEqual(watch.default_root(commands.run), Path(chosen))

    def test_the_lock_and_its_message_are_those_of_ci(self):
        text = (watch.REPOSITORY / "ci.ps1").read_text(encoding="utf-8")
        self.assertIn("[IO.File]::Open(\"$Root/ci.lock\", 'OpenOrCreate', 'ReadWrite', 'None')", text)
        self.assertIn(f"throw '{watch.BUSY}.'", text)

    def test_only_the_checkout_of_the_watcher_follows_main(self):
        own = (self.root / "watcher").resolve()
        for checkout, head, changes, moved in ((own, HEAD, "", True), (watch.REPOSITORY, HEAD, "", False),
                                               (own, MAIN, "", False), (own, HEAD, " M ci.ps1", False)):
            with (self.subTest(checkout=checkout, head=head, changes=changes),
                  mock.patch.object(watch, "REPOSITORY", checkout), contextlib.redirect_stdout(io.StringIO())):
                calls = []

                def git(arguments, **_):
                    calls.append(arguments)
                    return {"rev-parse": Result(0, head + "\n"),
                            "status": Result(0, changes)}.get(arguments[5], Result(0, ""))

                self.assertEqual(watch.follow(self.root, MAIN, git), moved)
                self.assertEqual([call[5:] for call in calls if call[5] == "checkout"],
                                 [["checkout", "--detach", MAIN]] if moved else [])

    def test_dry_run_changes_nothing(self):
        world = World(self.root / "none", [request(7, HEAD, False), request(8, FORK, True)])
        output = self.pass_over(world, dry_run=True)
        self.assertIn("would test 11111111 (full with delivery)", output)
        self.assertIn("pull request 7: would test 22222222 (fast)", output)
        self.assertNotIn(FORK[:8], output)
        self.assertEqual((world.posted, world.built), ([], []))
        self.assertFalse(world.root.exists())
        self.assertFalse([call for call in world.calls if "fetch" in call])

    def test_log_starts_again_past_the_limit(self):
        file = self.root / "watch.log"
        for size, kept in ((10, 10), (watch.LOG_LIMIT + 1, 0)):
            file.write_bytes(b"x" * size)
            watch.open_log(file).close()
            self.assertEqual(file.stat().st_size, kept)


if __name__ == "__main__":
    unittest.main()
