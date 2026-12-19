"""Falsification checks against real evidence, modifying only in-memory copies."""
import copy
import unittest
from audit import EVIDENCE, check_hashes, check_sandbox, read
import json


class ArchiveTests(unittest.TestCase):
    def setUp(self):
        self.binary = read(EVIDENCE/"run-b4/manifest.json")
        self.image = read(EVIDENCE/"sandbox/b4/image.json")
        self.report = read(EVIDENCE/"sandbox/b4/report.json")

    def test_guest(self):
        def check(data):
            check_sandbox(data, self.image, self.binary["aot"])
        check(self.report)
        for path, value in [
            (["broker", "measure", "requestId"], self.report["broker"]["status"]["requestId"]),
            (["broker", "measure", "generation"], "00000000-0000-0000-0000-000000000001"),
            (["broker", "imageMatched"], False), (["broker", "exitCode"], 1),
            (["cases", 0, "stdout"], ""), (["runtime", "sharedRuntimeObserved"], True),
            (["stagedSha256"], "0"*64), (["image", "imageId"], "incorrect")]:
            altered = copy.deepcopy(self.report)
            field = altered
            for key in path[:-1]:
                field = field[key]
            field[path[-1]] = value
            with self.subTest(path=path), self.assertRaises(ValueError):
                check(altered)

    def test_linkage(self):
        race = json.loads((EVIDENCE/"race/b4-linked/race.jsonl").read_bytes().splitlines()[0])
        idle = {d["mode"]: d for d in map(json.loads,(EVIDENCE/"idle/b4/idle.jsonl").read_bytes().splitlines())
                if "mode" in d}
        check_hashes(self.binary, race, idle)
        old = read(EVIDENCE/"run-b3/manifest.json")
        for field in race:
            with self.subTest(field=field), self.assertRaises(ValueError):
                check_hashes(self.binary,dict(race,**{field:"0"*64}),idle)
        with self.assertRaises(ValueError):
            check_hashes(self.binary, race, dict(idle, managed=dict(idle["managed"],
                         dll=old["managed"]["AL.Runtime.dll"])))


if __name__ == "__main__":
    unittest.main()
