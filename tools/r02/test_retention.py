from datetime import datetime, timedelta
import os
from pathlib import Path
import subprocess
import tempfile
import unittest

from Maintenance.processes import RunningImages
from Maintenance.retention import Action, Policy, apply, plan
from Release.cleanup import is_redirected, remove_tree

NOW = datetime(2026, 12, 20, 12, 0, 0)
POLICY = Policy()


class Running:
    def __init__(self, *folders):
        self.folders = [Path(folder) for folder in folders]

    def using(self, folder):
        return any(Path(folder) in (item, *item.parents) for item in self.folders)


def build(root, name, files, hours_old, size=10):
    """Create a folder whose newest file is hours_old hours before NOW."""
    folder = root / name
    stamp = (NOW - timedelta(hours=hours_old)).timestamp()
    for relative in files:
        path = folder / relative
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(b"x" * size)
        os.utime(path, (stamp, stamp))
    for directory in [folder, *[p for p in folder.rglob("*") if p.is_dir()]]:
        os.utime(directory, (stamp, stamp))
    return folder


def release(root, name, hours_old):
    return build(root, name, ["source/a.cs", "app/AL.Desktop.exe", "run.ready"], hours_old)


def snapshot(root):
    return sorted(path.relative_to(root).as_posix() for path in root.rglob("*"))


class RetentionChecks(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.root = Path(self.temporary.name) / "artifacts"
        self.root.mkdir()
        self.addCleanup(self.temporary.cleanup)

    def decisions(self, running=None, **options):
        actions = plan(self.root, POLICY, NOW, running or Running(), **options)
        return {action.path.name: action.op for action in actions}

    def test_keeps_the_newest_releases_and_removes_older_ones(self):
        for index, hours in enumerate((3, 5, 8, 30)):
            release(self.root, f"run-release-{index:032x}", hours)
        found = self.decisions()
        self.assertEqual([found[f"run-release-{i:032x}"] for i in range(4)], ["keep", "keep", "remove", "remove"])

    def test_release_in_use_or_pinned_is_never_removed(self):
        old = [release(self.root, f"run-release-{i:032x}", 10 + i) for i in range(4)]
        found = self.decisions(Running(old[3] / "app"), keep=[old[2]])
        self.assertEqual([found[folder.name] for folder in old], ["keep", "keep", "keep", "keep"])

    def test_incomplete_build_is_removed_only_when_idle(self):
        build(self.root, "run-release-" + "a" * 32, ["source/a.cs"], 0.2)
        build(self.root, "run-release-" + "b" * 32, ["source/a.cs"], 5)
        found = self.decisions()
        self.assertEqual(found["run-release-" + "a" * 32], "keep")
        self.assertEqual(found["run-release-" + "b" * 32], "remove")

    def test_recent_file_deep_inside_a_build_keeps_it(self):
        folder = build(self.root, "run-release-" + "c" * 32, ["source/a.cs", "logs/old.txt"], 9)
        fresh = folder / "logs" / "fresh.log"
        fresh.write_text("building", encoding="utf-8")
        os.utime(fresh, ((NOW - timedelta(minutes=5)).timestamp(),) * 2)
        self.assertEqual(self.decisions()[folder.name], "keep")

    def test_debug_keeps_only_the_newest(self):
        for index, hours in enumerate((4, 9)):
            build(self.root, f"run-debug-{index:032x}", ["source/a.cs", "app/AL.Desktop.exe"], hours)
        found = self.decisions()
        self.assertEqual([found[f"run-debug-{i:032x}"] for i in range(2)], ["keep", "remove"])

    def test_build_inputs_and_evidence_are_protected(self):
        build(self.root, "dsModuleApps", [".git/HEAD"], 900)
        build(self.root, "IT-0011", ["app/AL.Desktop.exe", "source/a.cs"], 900)
        build(self.root, "pinned", ["source/a.cs"], 900)
        found = self.decisions(keep=[self.root / "pinned"])
        self.assertEqual({found["dsModuleApps"], found["IT-0011"], found["pinned"]}, {"keep"})

    def test_stage_loses_intermediates_first_and_is_removed_later(self):
        build(self.root, "tests-new", ["source/a.cs", "artifacts/obj/big.o"], 5)
        build(self.root, "tests-old", ["source/a.cs", "artifacts/obj/big.o"], 100)
        build(self.root, "tests-live", ["source/a.cs", "lab/x.exe"], 100)
        build(self.root, "tests-done", ["source/a.cs"], 5)
        actions = {a.path.relative_to(self.root).as_posix(): a.op
                   for a in plan(self.root, POLICY, NOW, Running(self.root / "tests-live"))}
        self.assertEqual(actions, {"tests-new/artifacts": "trim", "tests-old": "remove",
                                   "tests-live": "keep", "tests-done": "keep"})

    def test_unknown_folders_are_only_reported_unless_an_age_is_given(self):
        build(self.root, "notes", ["a.txt"], 5000)
        self.assertEqual(self.decisions()["notes"], "report")
        age = Policy(other_max_age=timedelta(days=30))
        actions = {a.path.name: a.op for a in plan(self.root, age, NOW, Running())}
        self.assertEqual(actions["notes"], "remove")

    def test_runtime_generations_keep_newest_in_use_and_recent(self):
        runtime = self.root / "session-runtime"
        for name, hours in (("n1", 30), ("n2", 40), ("live", 300), ("recent", 50), ("stale", 400)):
            build(runtime, name, ["session.runtime", "AL.SessionHost.exe"], hours if name != "recent" else 50)
        os.utime(runtime / "recent" / "session.runtime", ((NOW - timedelta(hours=200)).timestamp(),) * 2)
        recent_marker = runtime / "recent" / "session.clients"
        recent_marker.write_text("1", encoding="utf-8")
        os.utime(recent_marker, ((NOW - timedelta(hours=2)).timestamp(),) * 2)
        os.utime(runtime / "recent", ((NOW - timedelta(hours=200)).timestamp(),) * 2)
        found = {a.path.name: a.op for a in plan(self.root, POLICY, NOW, Running(runtime / "live"))}
        self.assertEqual({k: found[k] for k in ("n1", "n2", "live", "recent", "stale")},
                         {"n1": "keep", "n2": "keep", "live": "keep", "recent": "keep", "stale": "remove"})

    def test_temp_removes_only_idle_al_folders_and_keeps_the_pinned_package(self):
        temp = Path(self.temporary.name) / "temp"
        build(temp, "AL-WR-1", ["lab/x.exe"], 100)
        build(temp, "AL-WR-2", ["lab/x.exe"], 3)
        build(temp, "AL-VTAlt0003", ["pkg/x.dll"], 900)
        build(temp, "Other", ["x"], 900)
        build(temp, "al-live", ["x"], 900)
        found = {a.path.name: a.op for a in plan(self.root, POLICY, NOW, Running(temp / "al-live"), temp=temp)}
        self.assertEqual(found, {"AL-WR-1": "remove", "AL-VTAlt0003": "keep"})

    def test_planning_does_not_change_the_disk(self):
        release(self.root, "run-release-" + "d" * 32, 40)
        build(self.root, "stage", ["source/a.cs", "artifacts/o"], 100)
        before = snapshot(self.root)
        plan(self.root, POLICY, NOW, Running())
        self.assertEqual(snapshot(self.root), before)

    def test_apply_removes_and_reports_freed_bytes(self):
        build(self.root, "run-release-" + "e" * 32, ["source/a.cs"], 9, size=100)
        build(self.root, "stage", ["source/a.cs", "artifacts/o"], 5, size=50)
        actions = plan(self.root, POLICY, NOW, Running())
        freed, failed = apply(actions, [self.root])
        self.assertEqual((freed, failed), (150, []))
        self.assertEqual(snapshot(self.root), ["stage", "stage/source", "stage/source/a.cs"])

    def test_apply_refuses_paths_outside_the_managed_folders(self):
        outside = build(Path(self.temporary.name), "elsewhere", ["a"], 100)
        with self.assertRaises(ValueError):
            apply([Action("remove", outside, "test", 1)], [self.root])
        self.assertTrue(outside.exists())


class RunningImagesChecks(unittest.TestCase):
    def test_matches_whole_folders_only(self):
        images = RunningImages(lambda: [r"C:\a\run-release-10\app\x.exe"])
        self.assertTrue(images.using(r"C:\a\run-release-10"))
        self.assertTrue(images.using(r"c:\A\RUN-RELEASE-10\app"))
        self.assertFalse(images.using(r"C:\a\run-release-1"))

    def test_lists_processes_once_and_only_when_asked(self):
        calls = []
        images = RunningImages(lambda: calls.append(1) or [])
        self.assertEqual(calls, [])
        images.using(r"C:\a"), images.using(r"C:\b")
        self.assertEqual(calls, [1])

    def test_unreadable_process_list_is_an_error_not_an_empty_answer(self):
        def fail():
            raise RuntimeError("cannot list running processes")

        with self.assertRaises(RuntimeError):
            RunningImages(fail).using(r"C:\a")


class CleanupChecks(unittest.TestCase):
    def test_removes_read_only_files(self):
        with tempfile.TemporaryDirectory() as temporary:
            folder = Path(temporary) / "tree"
            (folder / "sub").mkdir(parents=True)
            target = folder / "sub" / "locked.txt"
            target.write_text("x", encoding="utf-8")
            os.chmod(target, 0o444)
            self.assertTrue(remove_tree(folder))
            self.assertFalse(folder.exists())

    def test_junction_is_removed_without_touching_its_target(self):
        with tempfile.TemporaryDirectory() as temporary:
            target = Path(temporary) / "target"
            target.mkdir()
            (target / "keep.txt").write_text("keep", encoding="utf-8")
            link = Path(temporary) / "link"
            made = subprocess.run(["cmd", "/c", "mklink", "/J", str(link), str(target)], capture_output=True)
            if made.returncode:
                self.skipTest("junctions are unavailable")
            self.assertTrue(is_redirected(link))
            self.assertTrue(remove_tree(link))
            self.assertFalse(link.exists())
            self.assertEqual((target / "keep.txt").read_text(encoding="utf-8"), "keep")

    def test_missing_path_counts_as_removed(self):
        self.assertTrue(remove_tree(Path(tempfile.gettempdir()) / "al-prune-does-not-exist"))


if __name__ == "__main__":
    unittest.main()
