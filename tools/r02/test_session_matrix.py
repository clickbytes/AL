from pathlib import Path
import unittest
import uuid

from Measurements import compare_sessions as matrix, pressure


class MatrixChecks(unittest.TestCase):
    def test_control_never_uses_candidate(self):
        for suite in ("app", "rpc", "startup", "memory"):
            command = matrix.command(suite, "managed", "BASE", "CANDIDATE", Path("result"), control=True)
            self.assertNotIn("CANDIDATE", command)
            self.assertNotIn("--b", command)
            self.assertIn("pilot", command)

    def test_full_runs_use_candidate(self):
        for suite in matrix.SUITES:
            command = matrix.command(suite, "aot", "BASE", "CANDIDATE", Path("result"))
            self.assertIn("BASE", command)
            self.assertIn("CANDIDATE", command)
            self.assertNotIn("pilot", command)

    def test_no_pass_with_uncertain_control(self):
        self.assertEqual(matrix.decision(["inconclusive", "pass"]), "inconclusive")
        self.assertEqual(matrix.decision(["inconclusive", "regression"]), "regression")
        self.assertEqual(matrix.decision(["pass", "regression", "failed"]), "failed")

    def test_burst_replay(self):
        def sample(second):
            return dict(ns=second * 10**9, processes=[dict(pid=44, role="host", birth=10, cpuSeconds=0)])
        rows = [dict(instance=str(uuid.uuid4()), pair=pair, arm=arm, result="ok", owner=[44, 5, "gen"],
                     idle=[sample(0), sample(2)], latencyNs=[10] * pressure.CLIENTS)
                for _, pair, arm in pressure.m.schedule(["burst"], pressure.PAIRS, pressure.m.SEED)]
        meta = dict(logical=16, control=False)
        result = pressure.analyze(meta, rows)
        self.assertEqual(result["decision"], "pass")
        self.assertEqual(result["metrics"]["burst.launchAndListMs"]["B"]["n"], 160)
        rows[-1]["latencyNs"].pop()
        with self.assertRaisesRegex(ValueError, "bad_trial"):
            pressure.analyze(meta, rows)
        rows[-1]["result"] = "client_exit"
        self.assertEqual(pressure.analyze(meta, rows)["decision"], "failed")
