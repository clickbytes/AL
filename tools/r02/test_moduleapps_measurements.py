import gzip
import json
from pathlib import Path
import tempfile
import unittest
import uuid

from Measurements import moduleapps as m


class MeasurementChecks(unittest.TestCase):
    @unittest.skipUnless(m.os.name == "nt", "Windows process table")
    def test_bulk_thread_counter_tracks_current_process(self):
        process = m.psutil.Process()
        for _ in range(2):
            self.assertGreater(m.thread_counts()[process.pid], 0)

    def setUp(self):
        self.meta = dict(version=m.VERSION, mode="aot", scenarios=["probe"], pairs=3, seed=m.SEED,
                         images={a: dict(files={m.DESKTOP: "same"}) for a in "AB"},
                         control=True, profile="pilot")
        self.rows = [
            dict(version=m.VERSION, mode="aot", scenario=case, pair=pair, arm=arm, image="same",
                 instance=str(uuid.uuid4()), result="ok", startNs=i * 10, endNs=i * 10 + 5,
                 metrics={"elapsedMs": 500 if pair < 0 else 100 + pair})
            for i, (case, pair, arm) in enumerate(m.schedule(["probe"], 3, m.SEED))
        ]

    def test_compressed_replay_excludes_only_warmups(self):
        with tempfile.TemporaryDirectory() as folder:
            data = Path(folder) / "raw.jsonl.gz"
            with gzip.open(data, "wt", encoding="utf-8") as stream:
                for row in [self.meta, *self.rows]:
                    print(json.dumps(row), file=stream)
            report = m.replay(data)
        self.assertEqual(report["decision"], "pass")
        stats = report["metrics"]["probe.elapsedMs"]
        self.assertEqual(stats["A"], dict(n=3, median=101, p95=102, max=102))
        self.assertEqual(stats["deltaCI95"], [0, 0])

    def test_bad_trace_cannot_pass(self):
        for field, value in [("instance", self.rows[-2]["instance"]), ("arm", self.rows[-2]["arm"]),
                             ("mode", "managed"), ("image", "other"), ("endNs", 0),
                             ("metrics", {"elapsedMs": float("nan")}), ("metrics", {})]:
            with self.subTest(field=field), self.assertRaises(ValueError):
                m.analyze(self.meta, self.rows[:-1] + [{**self.rows[-1], field: value}])
        with self.assertRaises(ValueError):
            m.analyze(self.meta, self.rows[:-1])

    def test_warmup_and_measured_failures_are_reported(self):
        self.rows[0]["result"] = "timeout"
        self.rows[-1]["result"] = "failed"
        summary = m.analyze(self.meta, self.rows)
        self.assertEqual(summary["decision"], "failed")
        self.assertEqual([r[-1] for r in summary["failures"]], ["timeout", "failed"])

    def test_pair_bootstrap_thresholds(self):
        comparison = m.compare([(10, 12), (200, 202), (500, 502)], 100, False)
        self.assertEqual(comparison["deltaCI95"], [2, 2])
        self.assertEqual(comparison["threshold"], 25)
        self.assertEqual(m.compare([(100, 120)] * 5, 1, False)["decision"], "pass")
        self.assertEqual(m.compare([(100, 121)] * 5, 1, False)["decision"], "regression")
        self.assertEqual(m.compare([(100, 50)] * 5, 1, True)["decision"], "inconclusive")
        self.assertEqual(m.compare([(100, 100), (100, 145)], 1, False)["decision"], "inconclusive")
        self.assertNotIn("p99", m.describe(range(999)))
        self.assertEqual(m.describe(range(1, 1001))["p99"], 990)

    def test_desktop_contract(self):
        generation = str(uuid.uuid4())
        shells = [dict(Shell=shell, Generation=generation, Session=str(uuid.uuid4()),
                       FrameOffset=3, DrawMilliseconds=2.5) for shell in ("powershell", "cmd")]
        report = dict(Passed=True, Error=None, Shells=shells)
        self.assertEqual(m.desktop_metrics("probe", report), dict(powershellAckDrawMs=2.5, cmdAckDrawMs=2.5))
        for field, value in [("Generation", str(uuid.uuid4())), ("Session", shells[0]["Session"]),
                             ("Shell", "powershell"), ("FrameOffset", 0), ("DrawMilliseconds", -1)]:
            with self.subTest(field=field), self.assertRaises(ValueError):
                m.desktop_metrics("probe", dict(report, Shells=[shells[0], {**shells[1], field: value}]))
        synthetic = dict(report, Shells=[], SyntheticPixelsMatch=True, SyntheticDrawMilliseconds=1.5)
        self.assertEqual(m.desktop_metrics("self-test", synthetic), dict(syntheticDrawMs=1.5))
        with self.assertRaises(ValueError):
            m.desktop_metrics("self-test", dict(synthetic, SyntheticPixelsMatch=False))

    def test_memory_is_per_run_and_per_role(self):
        samples = []
        for t in range(3):
            processes = [dict(pid=i, birth=10, role=role, workingSet=1000 * 2**20,
                              private=(i + t) * 2**20, cpuSeconds=t / 4)
                         for i, role in enumerate(["desktop", "host"] + ["descendant"] * 8, 1)]
            samples.append(dict(ns=t * 10**9, processes=processes))
        metrics = m.memory_metrics(samples, 2, 4)
        self.assertEqual(metrics["desktopPrivateMiB"], 2)
        self.assertEqual(metrics["hostPeakMiB"], 4)
        self.assertEqual(metrics["hostGrowthMiB"], 2)
        self.assertEqual(metrics["hostCpuPercent"], 6.25)
        self.assertEqual(metrics["descendantPrivateMiB"], sum(range(4, 12)))
        self.assertEqual(metrics["descendantCpuPercent"], 50)
        samples[1]["processes"][-1]["birth"] += 1
        with self.assertRaisesRegex(ValueError, "changed_tree"):
            m.memory_metrics(samples, 2, 4)
        with self.assertRaisesRegex(ValueError, "sample_count"):
            m.memory_metrics(samples[1:], 2, 4)
        samples[1]["ns"] += 700_000_000
        with self.assertRaisesRegex(ValueError, "sampling_gap"):
            m.memory_metrics(samples, 2, 4)

    def test_memory_and_soak_thresholds(self):
        full = dict(self.meta, profile="full", control=False)
        memory = m.compare_memory("memory", "desktopPrivateMiB", [(30, 34)] * 5, full)
        self.assertEqual(memory["decision"], "regression")
        self.assertEqual(memory["threshold"], 3)
        self.assertEqual(memory["A"]["n"], 5)
        soak = m.compare_memory("soak", "hostGrowthMiB", [(-.5, 1.6)], full)
        self.assertEqual(soak["decision"], "regression")
        self.assertNotIn("deltaCI95", soak)
        for metric in ("hostCpuPercent", "descendantGrowthMiB"):
            self.assertEqual(m.compare_memory("soak", metric, [(0, 100)], full)["decision"], "descriptive")
        self.assertEqual(m.compare_memory("soak", "hostGrowthMiB", [(0, 100)], self.meta)["decision"],
                         "descriptive")

    def test_bundle_image_pin_is_mandatory(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            for name in (m.HOST, m.DESKTOP, *m.NATIVE):
                (root / name).parent.mkdir(parents=True, exist_ok=True)
                (root / name).write_bytes(name.encode())
            (root / "session.images").write_text(
                "".join(f"{m.sha(root / name)} {name}\n" for name in (m.HOST, m.DESKTOP)), encoding="utf-8")
            self.assertIn(m.DESKTOP, m.inventory(root)["files"])
            (root / m.HOST).write_bytes(b"changed")
            with self.assertRaisesRegex(ValueError, "image_pin"):
                m.inventory(root)

    def test_exact_preexisting_console_identity_survives_until_owner_exit(self):
        processes = [dict(pid=i, birth=i + 10, role=role, workingSet=1024, private=512,
                          cpuSeconds=1, handles=5, threads=2)
                     for i, role in enumerate(["desktop", "host"] + ["descendant"] * 9, 1)]
        row = dict(seconds=1, samples=[dict(ns=t * 10**9, processes=processes) for t in (0, 1)],
                   ownerBaseline=[dict(pid=3, birth=13, image="conhost.exe")],
                   before=dict(processes=processes[:4]), after=dict(processes=processes[:3]))
        result = m.memory_result(row, 4)
        self.assertEqual(result["descendantThreads"], 18)
        self.assertEqual(result["desktopAfterCloseMiB"], 512 / 2**20)
        for children in ([], [dict(processes[2], birth=14)], processes[2:4]):
            row["after"] = dict(processes=processes[:2] + children)
            with self.assertRaisesRegex(ValueError, "post_close_tree"):
                m.memory_result(row, 4)

    def test_startup_clock(self):
        row = dict(startNs=1, launchNs=100, mainNs=200, promptNs=1_000_100, readyNs=1_500_100,
                   observedNs=1_600_100, endNs=1_700_100)
        self.assertEqual(m.startup_result(row), dict(firstPromptMs=1, readyMs=1.5))
        with self.assertRaisesRegex(ValueError, "startup_clock"):
            m.startup_result(dict(row, mainNs=1_200_000))

    @staticmethod
    def rpc_records():
        return [dict(operation=name, ms=1.0, count=50 if name.startswith("list_") else 1,
                     bytes={"pty_1MiB": 1048560, "pty_16MiB": 16777200}.get(name, 0))
                for name, count in m.RPC_COUNTS.items() for _ in range(count)]

    def test_rpc_rejects_truncated_or_malformed_operations(self):
        records = self.rpc_records()
        self.assertEqual(len(records), 355)
        with self.assertRaisesRegex(ValueError, "rpc_incomplete"):
            m.rpc_values(records[:-1])
        for field, value in (("bytes", 16 * 1024**2), ("count", 50), ("ms", -1),
                             ("operation", "unknown"), ("shell", "never retain this")):
            with self.subTest(field=field), self.assertRaises(ValueError):
                m.rpc_values(records[:-1] + [{**records[-1], field: value}])

    def test_rpc_resamples_paired_runs_and_reports_real_byte_counts(self):
        a = m.rpc_values(self.rpc_records())
        b = m.rpc_values(self.rpc_records())
        b["pty_16MiB"] = [2.0]
        blocks = {i: {"A": a, "B": b} for i in range(10)}
        result = m.compare_rpc(blocks, dict(self.meta, control=False))
        self.assertEqual(result["create"]["pairs"], 10)
        self.assertEqual(result["create"]["A"]["n"], 300)
        self.assertIn("p99", result["resources"]["A"])
        self.assertEqual(result["list_4"]["A"]["n"], 10)
        self.assertEqual(result["list_4.throughput"]["A"]["median"], 50000)
        self.assertEqual(result["pty_16MiB.throughput"]["A"]["median"], 16777200000)
        self.assertEqual(result["pty_16MiB.throughput"]["decision"], "regression")
        self.assertEqual(result["pty_1MiB.throughput"]["decision"], "pass")
        schedule = list(m.schedule(["rpc"], 10, m.SEED))
        self.assertEqual(len(schedule), 20)
        self.assertEqual(min(pair for _, pair, _ in schedule), 0)
