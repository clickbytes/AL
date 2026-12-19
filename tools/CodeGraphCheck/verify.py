"""Isolated checks. Deliberately never starts the CodeGraph CLI."""
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import Mock, patch

import bindings
import check
import suggestion
from cli import EVIDENCE, REFERENCE, ROOT, Cli, Unavailable, has_index, verify_inputs
from contract import timestamp

sys.path.insert(0, str(Path(__file__).resolve().parent / "tests"))
import driver


ORACLE = json.loads((EVIDENCE / "oracle.json").read_bytes())


class MockGraph:
    def __init__(self, scenario):
        self.scenario = scenario

    def read(self, op, *_):
        return driver.reply(op, self.scenario)

    def suggest(self, oracle, stamp):
        command = ["rtk", "proxy", "dotnet", DLL, "suggest", ROOT / "START.MD", REFERENCE,
                   oracle["task"], ROOT, oracle["symbol"]["name"], stamp, sys.executable, driver.__file__]
        result = subprocess.run(command, env=dict(os.environ, CG_MOCK=self.scenario),
                                capture_output=True, timeout=12, check=True)
        return json.loads(result.stdout)


class GuardTests(unittest.TestCase):
    def test_absence_blocks_all_cli(self):
        with tempfile.TemporaryDirectory() as temp, patch.object(check, "ROOT", Path(temp)):
            cli = Mock()
            self.assertEqual(check.run(cli), {"status": "NO_INDEX", "CG05": "NOT RUN", "CG06": "NOT RUN"})
            self.assertFalse(cli.mock_calls)
            self.assertFalse(any(Path(temp).iterdir()))

    def test_missing_database_does_not_find_ancestor(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            (root / ".codegraph").mkdir()
            with self.assertRaisesRegex(Unavailable, "INVALID_INDEX"):
                has_index(root)
            self.assertFalse(any((root / ".codegraph").iterdir()))

    def test_write_operations_unavailable(self):
        cli = Cli(Path("unused"), Path("unused"))
        for operation in ("init", "index", "sync"):
            with self.assertRaises(ValueError):
                cli.read(operation)

    def test_input_hashes(self):
        verify_inputs()


class SimulatedGraphTests(unittest.TestCase):
    def test_suggest_against_simulated_missing_index(self):
        packet = MockGraph("missing").suggest(ORACLE, driver.STAMP)
        self.assertEqual(packet["result"]["impact"]["status"], "NO_INDEX")
        self.assertEqual(packet["result"]["suggestedTests"], [])
        self.assertEqual([r["operation"] for r in packet["calls"]], ["status"])

    def test_suggest_against_simulated_match(self):
        report = suggestion.check(MockGraph("match"), ORACLE, driver.STAMP)
        self.assertEqual(report["status"], "PASS")

    def test_pending_changes(self):
        with self.assertRaisesRegex(Unavailable, "STALE"):
            timestamp(driver.reply("status", "dirty"))

    def test_changed_timestamp_discards_result(self):
        fake = Mock()
        fake.read.side_effect = [driver.reply("status"), dict(driver.reply("status"),
                                                              lastIndexed="2026-12-19T00:00:00Z")]
        with (patch.object(check, "has_index", return_value=True),
              patch.object(suggestion, "check", return_value={"status": "PASS"}),
              patch.object(bindings, "check", return_value={"status": "PASS"})):
            with self.assertRaisesRegex(Unavailable, "INDEX_CHANGED"):
                check.run(fake)

    def test_overload_edges_use_source_id(self):
        # Two declarations under a single qualified name, plus one distinct target.
        path = "docs/evidence/IT-0007/cg/Fixture.cs"
        def node(name, row):
            return dict(name=name, filePath=path, startLine=row, kind="method", id=str(row))
        target = node("Twice", 9)
        packet = dict(symbol="Encode", file=path, filteredOut=False,
                      targets=[node("Encode", 10), node("Encode", 11)],
                      definitions=[dict(roots=["10", "11"], total=1, callees=[target],
                                        edges=[dict(kind="calls", source="11", target="9")])])
        fake = Mock()
        empty = dict(symbol="Twice", file=path, filteredOut=False, targets=[target],
                     definitions=[dict(roots=["9"], total=0, callees=[], edges=[])])
        fake.read.side_effect = lambda op, name, *_: empty if name == "Twice" else packet
        small = dict(ORACLE, callers={"Fixture.cs:10": "Encode", "Fixture.cs:11": "Encode",
                                      "Fixture.cs:9": "Twice"})
        result = bindings.check(fake, small)
        self.assertEqual(result["pairs"], [("Fixture.cs:11", "Fixture.cs:9")])
        self.assertEqual(result["status"], "FAIL")
        packet["definitions"][0]["truncated"] = True
        with self.assertRaisesRegex(Unavailable, "TRUNCATED"):
            bindings.check(fake, small)
        packet["definitions"][0].update(truncated=False, edges=[])
        with self.assertRaisesRegex(Unavailable, "INCOMPLETE_EDGES"):
            bindings.check(fake, small)

    def test_suggestion_cannot_change_task(self):
        graph = MockGraph("match")
        packet = graph.suggest(ORACLE, driver.STAMP)
        packet["task"]["status"] = "VERIFIED"
        graph.suggest = Mock(return_value=packet)
        with self.assertRaisesRegex(Unavailable, "TASK_CHANGED"):
            suggestion.check(graph, ORACLE, driver.STAMP)

    def test_mismatch_between_suggest_and_direct_impact(self):
        graph = MockGraph("match")
        packet = graph.suggest(ORACLE, driver.STAMP)
        packet["result"]["impact"]["affected"] = []
        graph.suggest = Mock(return_value=packet)
        with self.assertRaisesRegex(Unavailable, "IMPACT_MISMATCH"):
            suggestion.check(graph, ORACLE, driver.STAMP)


if __name__ == "__main__":
    DLL = Path(sys.argv.pop(1)).resolve(strict=True)
    unittest.main(verbosity=2)
