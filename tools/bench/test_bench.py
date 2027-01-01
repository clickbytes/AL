import json
from pathlib import Path
import sys
import tarfile
import unittest

import live
import measure
import report
from scenarios import make_output, make_packages
from stats import compare, paired, percentiles, summary

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "ci"))

from scratch import folder  # noqa: E402


def samples(al, plain, warm_up=99.0, succeeded=True):
    """Runs as the comparison records them: an uncounted run on each side, then the counted ones."""
    runs = [("al", False, warm_up, succeeded), ("plain", False, warm_up, True)]
    return runs + [("al", True, seconds, True) for seconds in al] + [("plain", True, seconds, True)
                                                                     for seconds in plain]


def document(*scenarios, threshold=1.05, priority="normal"):
    return {"started": "2027-01-01T12:00:00+01:00", "commit": "abc1234", "system": "Windows", "processors": 8,
            "priority": priority, "runs": 3, "threshold": threshold, "host": "a supplied build",
            "scenarios": list(scenarios)}


class StatisticsTests(unittest.TestCase):
    def test_median_extremes_and_spread(self):
        self.assertEqual(summary([3.0, 1.0, 2.0]),
                         {"count": 3, "p50": 2.0, "p95": 3.0, "p99": 3.0, "median": 2.0,
                          "min": 1.0, "max": 3.0, "spread": 1.0, "samples": [3.0, 1.0, 2.0]})
        self.assertEqual(summary([1.0, 2.0, 4.0, 3.0])["median"], 2.5)

    def test_tails_and_invalid_timings(self):
        self.assertEqual(percentiles(range(100, 0, -1)), {"count": 100, "p50": 50.5, "p95": 95, "p99": 99})
        for invalid in ([], [-1], [float("inf")], [float("nan")]):
            with self.assertRaises(ValueError):
                percentiles(invalid)

    def test_paired_seconds_keep_the_original_matching(self):
        result = paired(list(range(30, 0, -1)), [11] * 30)
        self.assertEqual(result["median"], 4.5)
        self.assertEqual(result["samples"][:2], [19, 18])
        self.assertEqual(result["medianInterval95"], [-1, 10])
        self.assertIsNone(paired([2.0] * 5, [1.0] * 5)["medianInterval95"])
        self.assertEqual(paired([2.0] * 6, [1.0] * 6)["medianInterval95"], [1, 1])
        with self.assertRaises(ValueError):
            paired([1], [1, 2])

    def test_ratio_of_medians_against_a_threshold(self):
        self.assertEqual(compare([2.1, 2.1, 9.0], [2.0, 2.0, 2.0], 1.05)["ratio"], 2.1 / 2.0)
        self.assertTrue(compare([2.1], [2.0], 1.05)["withinThreshold"])
        self.assertFalse(compare([2.12], [2.0], 1.05)["withinThreshold"])
        self.assertIsNone(compare([9.0], [1.0])["withinThreshold"])


class ReportTests(unittest.TestCase):
    def test_warm_up_runs_are_not_counted(self):
        result = report.scenario("output", "Output", samples([1.0, 2.0, 3.0], [1.0, 1.0, 1.0]), 1.05)
        self.assertEqual((result["al"]["samples"], result["plain"]["median"], result["ratio"]),
                         ([1.0, 2.0, 3.0], 1.0, 2.0))

    def test_a_failed_command_gives_no_numbers(self):
        result = report.scenario("output", "Output", samples([1.0], [1.0], succeeded=False))
        self.assertEqual(result["failed"], "the command failed in AL (1 of 4 runs)")

    def test_exit_codes(self):
        fast = report.scenario("a", "A", samples([1.05], [1.0]), 1.05)
        slow = report.scenario("b", "B", samples([1.06], [1.0]), 1.05)
        skipped = report.skipped("c", "C", "npm was not found on PATH")
        self.assertEqual(report.exit_code(document(fast, skipped)), 0)
        self.assertEqual(report.exit_code(document(fast, slow)), 1)
        self.assertEqual(report.exit_code(document(slow, report.failed("d", "D", "no"))), 2)
        self.assertEqual(report.exit_code(document(report.scenario("b", "B", samples([9.0], [1.0])))), 0)

    def test_markdown_table(self):
        text = report.markdown(document(report.scenario("a", "Build", samples([2.0, 2.4, 2.2], [2.0, 2.0, 2.0]), 1.05),
                                        report.skipped("c", "npm install", "npm was not found on PATH")))
        self.assertIn("Commit `abc1234`, Windows, 8 logical processors.", text)
        self.assertIn("Counted runs on each side: 3.", text)
        self.assertIn("| In AL, median | range | Plain console, median | range | Ratio | At most 1.05 |", text)
        self.assertIn("| Build | 2.200 s | 2.000 to 2.400 s | 2.000 s | 2.000 to 2.000 s | 1.100 | **no** |", text)
        self.assertIn("| npm install | skipped: npm was not found on PATH |  |  |  |  |  |", text)
        self.assertNotIn("At most", report.markdown(document(threshold=None)))

    def test_a_lowered_priority_is_named(self):
        self.assertNotIn("priority", report.markdown(document()))
        self.assertIn("ran at idle priority", report.markdown(document(priority="idle")))

    def test_both_forms_are_written(self):
        target = folder(self)
        result = document(report.scenario("a", "A", samples([1.0], [1.0])))
        written = report.write(target, "bench-1", result)
        self.assertEqual(json.loads(written[0].read_text(encoding="utf-8")), result)
        self.assertEqual(written[1].read_text(encoding="utf-8"), report.markdown(result))


class PlanTests(unittest.TestCase):
    def test_short_commands_run_thirty_matched_pairs_after_warmup(self):
        order = measure.order(2, "git-status")
        self.assertEqual(len(order), 62)
        self.assertEqual(order[2:6], [("al", True), ("plain", True), ("plain", True), ("al", True)])
        self.assertEqual(len(measure.order(35, "git-status")), 72)
        self.assertEqual(len(measure.order(2, "dotnet-build")), 6)

    def test_runs_alternate_after_a_warm_up(self):
        self.assertEqual(measure.order(3), [("al", False), ("plain", False), ("al", True), ("plain", True),
                                            ("plain", True), ("al", True), ("al", True), ("plain", True)])

    def test_a_step_is_a_line(self):
        self.assertEqual(measure.plan([measure.Step("al", r"F:\x", "dir")]), "al\tF:\\x\tdir\n")
        with self.assertRaisesRegex(ValueError, "one line"):
            measure.plan([measure.Step("al", "x", "dir\rdel")])

    def test_results_of_the_runner(self):
        self.assertEqual(measure.results("0\t1.5000\tok\r\n1\t2.0000\tfailed\r\n", 2), [(1.5, True), (2.0, False)])
        for output in ("0\t1.0\tok\n", "1\t1.0\tok\n0\t1.0\tok\n", "0\t1.0\tmaybe\n0\t1.0\tok\n"):
            with self.subTest(output), self.assertRaises(ValueError):
                measure.results(output, 2)


class LiveTests(unittest.TestCase):
    @staticmethod
    def sample(name, counts):
        def capture(n):
            return {**{group: {"cpuMs": n} for group in ("host", "runner", "shells")}, "runnerAllocatedBytes": n}
        return {"name": name, "elapsedMs": 3000, "before": capture(2), "after": capture(7),
                "panes": [{"readyMs": 17, "reads": n + 3, "frames": n, "screenTextBytes": 100 * n,
                           "writeToFrameMs": [i + 1] * n} for i, n in enumerate(counts)]}

    def test_idle_uses_timeout_reads_without_claiming_markers(self):
        idle = live.summarize("idle-8", json.dumps(self.sample("idle-8", [0] * 8)))
        self.assertEqual((idle["reads"], idle["frames"], idle["runnerAllocatedBytes"]), (24, 0, 5))
        self.assertNotIn("workerMs", idle)
        result = dict(document(idle), mode="live")
        del result["runs"]
        self.assertIn("| idle-8 | 3000 | 5.0 | 5.0 | 5.0 | 0 | idle |", report.markdown(result))

    def test_foreground_samples_stay_separate(self):
        sample = self.sample("focus-32", [30] + 31 * [6])
        parsed = live.summarize("focus-32", json.dumps(sample))
        self.assertEqual(parsed["focusMs"]["count"], 30)
        self.assertEqual(parsed["workerMs"]["count"], 186)
        self.assertEqual(parsed["workerMs"]["p50"], 17)
        self.assertEqual(parsed["screenTextBytes"], 21600)
        self.assertEqual(parsed["panes"], sample["panes"])
        self.assertIn("1.00 / 1.00 / 1.00", live.markdown([parsed]))

    def test_incomplete_measurement_fails(self):
        for case, counts in [("output-8", [30] * 7), ("agents-16", [11] * 16), ("idle-1", [1])]:
            with self.subTest(case), self.assertRaises(ValueError):
                live.summarize(case, json.dumps(self.sample(case, counts)))


class FixtureTests(unittest.TestCase):
    def test_output_has_the_size_in_narrow_lines(self):
        file = folder(self) / "big.txt"
        make_output(file, 1_500_000)
        data = file.read_bytes()
        self.assertEqual(len(data), 2_000_000)
        self.assertEqual({len(line) for line in data.split(b"\r\n")[:-1]}, {98})

    def test_packages_are_tarballs_that_the_manifest_names(self):
        target = folder(self) / "tarballs"
        manifest = json.loads(make_packages(target, 2, 3))
        self.assertEqual(manifest["dependencies"]["bench-package-01"], "file:../tarballs/bench-package-01.tgz")
        with tarfile.open(target / "bench-package-01.tgz") as archive:
            self.assertEqual(sorted(archive.getnames()),
                             ["package/lib/m00.js", "package/lib/m01.js", "package/lib/m02.js", "package/package.json"])


if __name__ == "__main__":
    unittest.main()
