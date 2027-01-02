from contextlib import contextmanager
import json
import os
from pathlib import Path
import shutil
import tempfile
import unittest
from unittest.mock import patch

import soak
import soak_stage
import soak_trace


@contextmanager
def trial():
    parent = Path(tempfile.gettempdir()).resolve()
    root = Path(tempfile.mkdtemp(dir=parent, prefix="al-soak-trial-")).resolve()
    try:
        yield root
    except BaseException:
        print(f"Failed trial retained at {root}")
        raise
    else:
        if root.parent != parent or not root.name.startswith("al-soak-trial-"):
            raise RuntimeError("Unexpected trial location")
        shutil.rmtree(root)


def trace(epoch=1, pid=10, startup=20):
    lines = [f"LIVE {pid} {startup} {'a' * 32} {'b' * 32} 30 40 {epoch}"]
    lines.extend(f"DRAW {i} {i + 1}.5" for i in range(7))
    for when, phase in [(1, "active"), (2, "idle")]:
        for role, process, start in [("host", pid, startup), ("shell", 30, 40), ("desktop", 50, 60),
                                     ("worker", 70, 80)]:
            lines.append(f"SAMPLE {when} {phase} {role} {process} {start} 500 1000 12 3")
    return [*lines, "PASS"]


def fixture(root):
    for name in ("soak-inputs.json", "published-lab.json"):
        (root / name).write_bytes(b"{}")
    target = root / "fake"
    target.mkdir()
    for name in ("AL.Desktop.exe", "AL.SessionHost.exe", "TerminalFixture.exe"):
        (target / name).write_bytes(b"test")
    return target


def published_lab(root):
    target = root / "lab"
    (target / "x64").mkdir(parents=True)
    for name in (*[f"{app}.exe" for app in soak_stage.recovery.APPS],
                 "TerminalFixture.exe", "x64/OpenConsole.exe", "conpty.dll"):
        (target / name).write_bytes(b"published")
    soak_stage.publish.seal(target, soak_stage.recovery.APPS)
    return target


class SoakChecks(unittest.TestCase):
    def test_private_modes_only_add_hashed_sources_without_rewriting_desktop(self):
        with trial() as root:
            published = published_lab(root / "published")
            stage = root / "isolated"
            # Exercise both private source stages without the external ModuleApps checkout or a compiler.
            with patch.object(soak_stage.publish, "SHARED", ()), patch.object(soak_stage, "publish_instrumented") as build:
                soak_stage.build(stage, published)
            project = build.call_args.args[1]
            source = stage / "source"
            baseline, recovery, soak = (json.loads((stage / f"{name}-inputs.json").read_bytes())
                                        for name in ("desktop", "test", "soak"))
            original = soak_stage.publish.ROOT / project.relative_to(source)
            entry = (original / "Program.cs").read_bytes()
            self.assertEqual(entry, (project / "Program.cs").read_bytes())
            for mode in (b"--window-recovery", b"--screens", b"--resurrection", b"--soak"):
                self.assertNotIn(mode, entry)
            private = (project / "PrivateProbes").relative_to(source)

            def probes(folder, names):
                return {(private / name).as_posix(): soak_stage.publish.digest(folder / name) for name in names}

            expected = probes(Path(soak_stage.recovery.__file__).parent, (
                "RecoveryStartup.cs", "WindowRecoveryProbe.cs", "ResurrectionProbe.cs", "ScreenOpeningProbe.cs"))
            endurance = probes(Path(soak_stage.__file__).with_name("soak"), ("SoakStartup.cs", "SoakProbe.cs"))
            self.assertTrue(baseline.keys().isdisjoint(expected.keys() | endurance.keys()))
            self.assertEqual(recovery, baseline | expected)
            self.assertEqual(soak, recovery | endurance)
            self.assertEqual(soak, soak_stage.publish.inventory(source))

    @unittest.skipUnless(os.name == "nt", "Windows executable lock semantics")
    def test_waits_for_exclusive_image_access_before_removing_stage(self):
        recovery = soak_stage.recovery
        with trial() as root:
            lab = root / "lab"
            lab.mkdir()
            image = lab / "AL.SessionHost.exe"
            image.write_bytes(b"synthetic executable")
            report = root / "result.txt"
            report.write_bytes(b"PASS")
            with image.open("rb") as locked, patch.object(recovery.time, "sleep",
                                                         side_effect=lambda _: locked.close()) as wait:
                soak_stage.discard(root)
                self.assertTrue(wait.called)
            self.assertFalse(lab.exists())
            self.assertEqual(report.read_bytes(), b"PASS")

    @unittest.skipUnless(os.name == "nt", "Windows executable lock semantics")
    def test_persistent_lock_retains_the_original_stage(self):
        recovery = soak_stage.recovery
        with trial() as root:
            lab = root / "lab"
            lab.mkdir()
            image = lab / "AL.SessionHost.exe"
            image.write_bytes(b"busy")
            companion = lab / "AL.Desktop.exe"
            companion.write_bytes(b"intact")
            with image.open("rb"), patch.object(recovery.time, "monotonic", side_effect=[0, 21]):
                with self.assertRaises(TimeoutError) as failure:
                    soak_stage.discard(root)
            self.assertIsInstance(failure.exception.__cause__, OSError)
            self.assertEqual(companion.read_bytes(), b"intact")
            self.assertEqual(image.read_bytes(), b"busy")

    def test_original_failure_survives_cleanup_failure(self):
        with trial() as root:
            target = fixture(root)
            errors = [RuntimeError("probe failed"), ValueError("cleanup failed")]
            with patch.object(soak, "launch", side_effect=errors):
                with self.assertRaisesRegex(RuntimeError, "probe failed") as failure:
                    soak.exercise(root, target, "smoke")
            self.assertIn("cleanup failed", str(failure.exception.__notes__))
            self.assertEqual("RuntimeError", json.loads((root / "result.json").read_bytes())["failure_type"])

    def test_isolated_lab_keeps_the_published_manifest(self):
        with trial() as root:
            target = published_lab(root)
            before = (root / "lab.json").read_bytes()
            (root / "desktop").mkdir()
            (root / "desktop" / "AL.Desktop.exe").write_bytes(b"instrumented")
            self.assertEqual(target, soak_stage.seal(root))
            self.assertEqual(before, (root / "published-lab.json").read_bytes())
            self.assertNotEqual(before, (root / "lab.json").read_bytes())

    def test_exact_identity_and_writer(self):
        baseline = soak_trace.cycle(trace(), 10, 2)
        current = soak_trace.cycle(trace(2), 10, 2, baseline)
        self.assertEqual(0, current["missed_steps"])
        self.assertEqual(7.5, current["draw_p95_ms"])
        for invalid in [trace(), trace(2, 11), trace(2, startup=21)]:
            with self.assertRaises(ValueError):
                soak_trace.cycle(invalid, 10, 2, baseline)

    def test_missing_draw_report_or_resource_sample(self):
        lines = trace()
        lines.pop(3)
        self.assertEqual(1, soak_trace.cycle(lines, 10, 2)["missed_steps"])
        for invalid in [lines[:-1], lines[:-2] + ["PASS"], lines[:-1] + ["FAIL"]]:
            with self.assertRaises(ValueError):
                soak_trace.cycle(invalid, 10, 2)

    def test_equivalent_intervals_after_warmup(self):
        cycles = [soak_trace.cycle(trace(n + 1), 10, 2) for n in range(7)]
        for i, cycle in enumerate(cycles):
            cycle["medians"]["idle.host"]["handles"] = 10000 if i == 0 else i
        self.assertEqual({}, soak_trace.trends(cycles[:6]))
        result = soak_trace.trends(cycles)
        self.assertEqual(3, result["idle.host.handles"]["delta"])
        self.assertEqual(0, result["active.host.handles"]["delta"])

    def test_pilot_must_match(self):
        inputs = {"source": "a"}
        with trial() as folder:
            result = folder / "report.json"
            for status, count in (("completed", 11), ("incomplete", 12), ("completed", 12)):
                soak.checkpoint(result, {"mode": "pilot", "status": status, "cycles": [None] * count,
                                         "inputs": inputs, "missed_steps": 0, "errors": 0, "survivors": []})
                with self.assertRaises(ValueError):
                    soak.require_pilot(result, {"source": "other"})
                if status != "completed" or count < 12:
                    with self.assertRaises(ValueError):
                        soak.require_pilot(result, inputs)
                else:
                    soak.require_pilot(result, inputs)

    def test_cleanup_and_partial_evidence_on_failed_resume(self):
        with trial() as root:
            target = fixture(root)
            with patch.object(soak, "launch", side_effect=[trace(), trace(2, 11), ["PASS"]]) as call:
                with self.assertRaisesRegex(ValueError, "different process"):
                    soak.exercise(root, target, "smoke")
                self.assertEqual(["start", "resume", "cleanup"], [args.args[3] for args in call.call_args_list])
            result = json.loads((root / "result.json").read_bytes())
            self.assertEqual(1, result["errors"])
            self.assertEqual(1, len(result["cycles"]))
            self.assertEqual("incomplete", result["status"])

    def test_completion_requires_observed_processes_to_exit(self):
        for survivor in [False, True]:
            with trial() as root:
                target = fixture(root)
                with patch.object(soak, "launch", side_effect=[trace(), trace(2), ["PASS"]]), \
                        patch.object(soak_trace, "same_process", return_value=survivor):
                    if survivor:
                        with self.assertRaisesRegex(RuntimeError, "remained alive"):
                            soak.exercise(root, target, "smoke")
                    else:
                        soak.exercise(root, target, "smoke")
                result = json.loads((root / "result.json").read_bytes())
                self.assertEqual("incomplete" if survivor else "completed", result["status"])
                self.assertEqual(survivor, bool(result["survivors"]))
