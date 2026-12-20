from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

import publish


def fake_build(out, work, *args, **kwargs):
    (work / "AL.SessionHost-0.2.0" / "obj").mkdir(parents=True)
    (work / "AL.SessionHost-0.2.0" / "obj" / "project.assets.json").write_text("{}", encoding="utf-8")
    (out / "app").mkdir()
    (out / "app" / "AL.Desktop.exe").write_bytes(b"image")
    (out / "AL.Desktop-0.2.0.log").write_text("log", encoding="utf-8")


def failing_build(out, work, *args, **kwargs):
    fake_build(out, work)
    raise ValueError("publication failed")


class StageCleanupChecks(unittest.TestCase):
    def stage(self, build, **options):
        with tempfile.TemporaryDirectory() as temporary:
            out = Path(temporary) / "stage"
            work_root = Path(temporary) / "work"
            options = {k: (work_root if v == "WORK" else v) for k, v in options.items()}
            error = None
            with patch("publish.build_stage", side_effect=build):
                try:
                    publish.stage(out, Path("core.dll"), False, **options)
                except ValueError as raised:
                    error = raised
            return out, work_root, error, snapshot(Path(temporary))

    def test_success_keeps_the_release_and_drops_the_intermediates(self):
        out, _, error, files = self.stage(fake_build)
        self.assertIsNone(error)
        self.assertEqual(files, {"stage/app/AL.Desktop.exe", "stage/AL.Desktop-0.2.0.log"})

    def test_failed_build_is_cleaned_too_and_keeps_its_log(self):
        _, _, error, files = self.stage(failing_build)
        self.assertEqual(str(error), "publication failed")
        self.assertIn("stage/AL.Desktop-0.2.0.log", files)
        self.assertFalse(any("/artifacts/" in name for name in files))

    def test_keep_intermediates_retains_them(self):
        _, _, _, files = self.stage(fake_build, keep_intermediates=True)
        self.assertIn("stage/artifacts/AL.SessionHost-0.2.0/obj/project.assets.json", files)

    def test_work_directory_outside_the_stage_is_used_and_removed(self):
        seen = []

        def build(out, work, *args, **kwargs):
            seen.append(work)
            fake_build(out, work)
            self.assertTrue(work.is_dir())

        out, work_root, error, files = self.stage(build, work_dir="WORK")
        self.assertIsNone(error)
        self.assertEqual(seen[0], work_root.resolve() / "stage")
        self.assertFalse(any(name.startswith("work/stage") for name in files))
        self.assertFalse(any("/artifacts" in name for name in files))

    def test_existing_work_directory_is_refused(self):
        with tempfile.TemporaryDirectory() as temporary:
            work_root = Path(temporary) / "work"
            (work_root / "stage").mkdir(parents=True)
            with patch("publish.build_stage") as build, self.assertRaises(ValueError):
                publish.stage(Path(temporary) / "stage", Path("core.dll"), False, work_dir=work_root)
            build.assert_not_called()
            self.assertFalse((Path(temporary) / "stage").exists())


def snapshot(root):
    return {path.relative_to(root).as_posix() for path in root.rglob("*") if path.is_file()}


if __name__ == "__main__":
    unittest.main()
