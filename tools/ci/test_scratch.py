import contextlib
import io
import shutil
import unittest

import scratch


def fail_in_a_subtest(case):
    with case.subTest("part"):
        case.fail("expected")


class ScratchTests(unittest.TestCase):
    def folder_after(self, body):
        made = []

        class Case(unittest.TestCase):
            def test(case):
                made.append(scratch.folder(case))
                body(case)

        with contextlib.redirect_stdout(io.StringIO()):
            Case("test").run(unittest.TestResult())
        self.addCleanup(shutil.rmtree, made[0], ignore_errors=True)
        return made[0]

    def test_removed_after_a_pass(self):
        self.assertFalse(self.folder_after(lambda case: None).exists())

    def test_kept_after_a_failure_also_inside_a_subtest(self):
        for body in (lambda case: case.fail("expected"), fail_in_a_subtest, lambda case: 1 / 0):
            with self.subTest(body=body):
                self.assertTrue(self.folder_after(body).exists())


if __name__ == "__main__":
    unittest.main()
