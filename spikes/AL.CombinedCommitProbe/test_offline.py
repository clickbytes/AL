"""Synthetic joins of existing recordings for offline verifier tests only."""
import base64
from copy import deepcopy
import json
import unittest

from audit import ROOT, LIMIT, audit

EVIDENCE = ROOT / "docs/evidence"


def joined(control=False):
    """Produce a test fixture entirely in memory. This is not a measurement."""
    group = "01-A-control" if control else "02-A-limit"
    data = json.loads((EVIDENCE / f"IT-0008C/group-commit/group-01/{group}.json").read_bytes())
    original = json.loads((EVIDENCE / "IT-0008/combined/01.json").read_bytes())
    visits = original["visits"]
    for visit in visits:
        visit["receipt"]["observed"].update(rootPid=data["root"]["pid"], childPid=data["child"]["pid"])
    owner = dict(pid=visits[0]["receipt"]["observed"]["ownerPid"], createdFileTime="12345")
    checks = []
    data.update(activeBeforeResume=1, mode="control" if control else "limit", owner=owner, ownerAtStop=owner,
                session=dict(cpu=original["cpu"], visits=visits, checks=checks))
    buf = bytearray(base64.b64decode(data["stream"]).split(b"EV:reserve")[0])
    clock = 0

    def checkpoint(stage, count):
        nonlocal clock
        clock += 1000
        if count:
            buf.extend(f"AL-COUNT:{count}:\n".encode())
        sample = data["points"][-1 if len(checks) >= 7 else 0]
        checks.append(dict(stage=stage, timeUs=clock, offset=len(buf), active=2,
                           rootMember=True, childMember=True, root=deepcopy(data["root"]),
                           child=deepcopy(data["child"]), counter=count, usage=deepcopy(sample["usage"]),
                           rootPrivateUsage=sample["rootPrivateUsage"], childPrivateUsage=sample["childPrivateUsage"]))

    def exchange(visit):
        key = visit["receipt"]["key"]
        checkpoint("send-" + key, visit["receipt"]["observed"]["counter"])
        buf.extend(f"AL-ACK-{key}\n".encode())
        checkpoint("ack-" + key, visit["counterAfterExit"])

    checkpoint("start", 0)
    for s in original["cpu"]["samples"]:
        buf.extend(f"AL-COUNT:{s['counter']}:\n".encode())
    clock += 13_000_000
    checkpoint("measured", original["cpu"]["samples"][-1]["counter"])
    exchange(visits[0])
    exchange(visits[1])
    checkpoint("detached", visits[1]["counterAfterExit"])
    for packet in data["packets"]:
        packet["receiptUs"] += clock
    previous = b""
    for i, point in enumerate(data["points"]):
        for key in ("sendUs", "responseUs", "endUs"):
            point[key] += clock
        point["offset"] = len(buf)
        keys = ("phase", "attempt", "error", "committed", "reserved", "free", "before", "after")
        value = "EV:" + ":".join(str(point[k]) for k in keys) + f":WAIT#{i}#\n"
        buf.extend(previous + value.encode())  # Simulated redraw before each new response.
        previous = value.encode()
        point["replyEnd"] = len(buf)
    clock = data["points"][-1]["endUs"]
    buf.extend(b"EV-RECOVERED-z\n")
    checkpoint("released", visits[1]["counterWhileDetached"])
    exchange(visits[2])
    checkpoint("finished", visits[2]["counterWhileDetached"])
    data["stream"] = base64.b64encode(buf).decode()
    return data


class AuditTests(unittest.TestCase):
    def test_control_and_limit_with_redraw(self):
        for control in (True, False):
            data = joined(control)
            summary = audit(data, data["mode"], 0)
            self.assertEqual(summary["cpu"]["status"], "PASS")
            self.assertEqual(summary["memory"]["v2"], "PASS")
            self.assertEqual(summary["memory"]["historical"], "CONTROL" if control else "FAIL")

    def test_stale_redraw_or_conflict(self):
        d = joined()
        buf = base64.b64decode(d["stream"])
        for changed in (buf.replace(b":WAIT#3#", b":WAIT#2#"),
                        buf + b"EV:commit:1:0:1:0:0:R:C:WAIT#1#"):
            d["stream"] = base64.b64encode(changed)
            with self.assertRaises(ValueError):
                audit(d, "limit", 0)

    def test_identity_cleanup_and_progress(self):
        for mutate in [
            lambda d: d["session"]["checks"][-1]["root"].update(createdFileTime="2"),
            lambda d: d["session"]["checks"][6].update(active=1),
            lambda d: d["session"]["visits"][1].update(forcedExit=False),
            lambda d: d["session"]["visits"][2]["receipt"]["observed"].update(generation=2),
            lambda d: d["session"]["visits"][2].update(counterWhileDetached=0),
            lambda d: d["session"]["cpu"]["samples"][0].update(elapsed100ns=10),
            lambda d: d.update(ownerAtStop={}),
            lambda d: d.update(activeAfter=1),
            lambda d: d["points"][0].update(sendUs=1),
        ]:
            d = joined()
            mutate(d)
            with self.assertRaises(ValueError):
                audit(d, "limit", 0)

    def test_memory_boundaries(self):
        for field in ("rootPrivateUsage", "currentBytes"):
            d = joined()
            c = d["session"]["checks"][2]
            if field == "currentBytes":
                c["usage"][field] = LIMIT + 1
            else:
                c[field] = LIMIT - c["childPrivateUsage"] + 1
            self.assertEqual(audit(d, "limit", 0)["memory"]["v2"], "FAIL")

    def test_wrong_recipient_and_absent_notification(self):
        d = joined()
        packet = next(p for p in d["packets"] if p["code"] == 10)
        packet["processId"] = d["root"]["pid"]
        self.assertEqual(audit(d, "limit", 0)["memory"]["v2"], "FAIL")
        d["packets"].remove(packet)
        self.assertEqual(audit(d, "limit", 0)["memory"]["v2"], "INCONCLUSIVE")

    def test_lower_bounds_and_asynchronous_reads(self):
        for field in ("currentBytes", "childPrivateUsage"):
            d = joined()
            point = d["points"][3]
            (point["usage"] if field == "currentBytes" else point)[field] = 1
            with self.assertRaises(ValueError):
                audit(d, "limit", 0)
        d = joined()
        d["points"][3]["usage"]["currentBytes"] -= 4096
        self.assertEqual(audit(d, "limit", 0)["memory"]["v2"], "INCONCLUSIVE")

    def test_inconsistent_peaks(self):
        d = joined()
        d["session"]["checks"][7]["usage"]["peakBytes"] = 999999999
        with self.assertRaises(ValueError):
            audit(d, "limit", 0)
        d = joined()
        d["afterUsage"]["peakBytes"] += 1
        with self.assertRaises(ValueError):
            audit(d, "limit", 0)

    def test_cpu_outside_interval(self):
        d = joined()
        for c in d["session"]["checks"][:6]:
            c["timeUs"] = 0
        with self.assertRaises(ValueError):
            audit(d, "limit", 0)

    def test_receipt_before_port_read(self):
        for phase in ("response", "grace"):
            d = joined()
            packet = next(p for p in d["packets"] if p["code"] == 10)
            packet.update(stage=phase, receiptUs=d["points"][-2]["sendUs"])
            with self.assertRaises(ValueError):
                audit(d, "limit", 0)

    def test_startup_error(self):
        d = joined()
        successful = deepcopy(d)
        d.update(mode="startup-stop", completed=False, child=None, previousSuspendCount=None,
                 parentBefore=None, childExitCode=None, session=None, points=[],
                 parentAfter=None, afterWork=None, afterUsage=None, initialTree=None,
                 sameProcesses=None, recovered=False,
                 stream="", packets=[],
                 failure="Injected failure before resume")
        self.assertEqual(audit(d, "startup-stop", 1)["startupCleanup"], "PASS")
        for key in ("previousSuspendCount", "parentAfter", "afterWork", "afterUsage", "initialTree",
                    "sameProcesses", "recovered", "session", "child", "points", "parentBefore"):
            with self.assertRaises(ValueError):
                audit({**d, key: successful[key]}, "startup-stop", 1)


if __name__ == "__main__":
    unittest.main()
