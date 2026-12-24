"""A temporary folder for one test, removed on success and kept with its location on failure."""
from pathlib import Path
import shutil
import tempfile


def folder(test):
    path = Path(tempfile.mkdtemp(prefix="al-ci-test-"))

    def remove():
        result = test._outcome.result
        # A failure inside subTest is recorded for the subtest, which names its test.
        if any(test in (each, getattr(each, "test_case", None)) for each, _ in result.errors + result.failures):
            print(f"Retained failed fixture at {path}")
        else:
            shutil.rmtree(path)

    test.addCleanup(remove)
    return path
