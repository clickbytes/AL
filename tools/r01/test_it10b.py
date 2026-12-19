"""Negative checks on copies of b9 evidence. No live broker or workspace writes."""
import copy
import json
from pathlib import Path
import tempfile
import unittest

from verify_it10b import (EVIDENCE, diagnose_ipc, read, verify_build, verify_policy,
                         verify_receiver, verify_tests)


class ReplayTests(unittest.TestCase):
    def setUp(self):
        self.manifest = read(EVIDENCE/"run-b9/manifest.json")

    def test_publication_swap(self):
        info = read(EVIDENCE/"build/b9-artifacts.json")
        verify_build(self.manifest,info)
        for key in info:
            if key.startswith(("managed/publish/AL.Runtime/","native/publish/AL.Runtime/")):
                with self.subTest(key=key), self.assertRaises(ValueError):
                    verify_build(self.manifest,{**info,key:"f"*64})

    def test_post_denial_effect(self):
        rows = read(EVIDENCE/"policy/selfcheck-b9.json")
        diagnose_ipc.check(rows,self.manifest)
        for mode in range(3):
            for i in range(3):
                changed = copy.deepcopy(rows)
                changed[mode]["result"]["checks"][i]["afterDenial"] = 31
                with self.subTest(mode=mode,trial=i), self.assertRaises(ValueError):
                    diagnose_ipc.check(changed,self.manifest)

    def test_wrong_owner_and_denial(self):
        data = (EVIDENCE/"policy/b9.jsonl").read_bytes()
        rows = list(map(json.loads,data.splitlines()))
        verify_policy.check(iter(rows),self.manifest)
        for i in (1,6):
            changed = copy.deepcopy(rows)
            changed[i]["owner"] += 1
            with self.assertRaises(ValueError):
                verify_policy.check(iter(changed),self.manifest)
            changed = copy.deepcopy(rows)
            changed[i]["cases"][0]["reply"] = {"error":"timeout"}
            with self.assertRaises(ValueError):
                verify_policy.check(iter(changed),self.manifest)

    def test_receiver_classification_time_and_identity(self):
        path = EVIDENCE/"transport/b9-receiver-aot.log"
        verify_receiver.check(path)
        lines = path.read_text().splitlines()
        first = dict(f.split("=",1) for f in lines[0].split()[1:])
        second = dict(f.split("=",1) for f in lines[1].split()[1:])
        with tempfile.TemporaryDirectory() as work:
            scratch = Path(work)/"altered.log"
            for key, replacement in (("control","owner_unavailable"), ("recoveredMs","6001"),
                                     ("s",first["s"]),("born","1"),("expired","19")):
                changed = lines.copy()
                changed[1] = lines[1].replace(f"{key}={second[key]}",f"{key}={replacement}")
                scratch.write_text("\n".join(changed))
                with self.subTest(key=key), self.assertRaises(ValueError):
                    verify_receiver.check(scratch)

    def test_missing_suite(self):
        log = (EVIDENCE/"rebuild-b9-01.log").read_text(encoding="utf-8")
        verify_tests(EVIDENCE,log)
        with self.assertRaises(ValueError):
            verify_tests(EVIDENCE,log.replace("PASS child client reconnect","skipped"))


if __name__ == "__main__":
    unittest.main()
