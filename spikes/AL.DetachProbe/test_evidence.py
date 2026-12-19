"""Mutation tests for the two attachment pilots. No live process required."""
import copy
import json
import unittest
from verify import ROOT, session, verify


class AttachmentEvidence(unittest.TestCase):
    def setUp(self):
        self.base=ROOT/"docs/evidence/IT-0008C/detach"
        self.path=self.base/"pilot-02"
        self.trace=[json.loads(line) for line in (self.path/"trace.jsonl").read_bytes().splitlines()]
        self.raw=(self.path/"pty.bin").read_bytes()

    def test_repeat(self):
        for name in ("pilot-01","pilot-02"):
            self.assertEqual(verify(self.base/name),json.loads((self.base/(name+"-summary.json")).read_bytes()))

    def mutation(self, index, path, value):
        trace=copy.deepcopy(self.trace)
        obj=trace[index]["Data"]
        *keys,last=path.split("/")
        for k in keys:
            obj=obj[k]
        obj[last]=value
        with self.assertRaises(ValueError,msg=path):
            session(trace,self.raw,True)

    def test_generation(self):
        self.mutation(-2,"Client/Request/Reference/Generation",2)
        self.mutation(-1,"Owner/Born","0")

    def test_receipt(self):
        self.mutation(-2,"Client/Applied",17)
        self.mutation(-3,"Client/Receipt/Step",99)
        self.mutation(-2,"Client/Request/Offset",0)
        self.mutation(-2,"Client/Echo/Marker","wrong")

    def test_continuity(self):
        self.mutation(-3,"Client/Exit",0)
        self.mutation(-2,"AtExit",0)
        self.mutation(-2,"DetachedOffset",10)
        self.mutation(-2,"Client/Welcome/Data/Missing",0)
        self.mutation(-3,"Client/Welcome/Data/Changes","")

    def test_denial_and_cleanup(self):
        self.mutation(3,"Welcome",{})
        self.mutation(4,"Status","ok")
        self.mutation(-1,"Active",1)
        self.mutation(-1,"Policy/CpuRate",0)

    def test_extra_ghost_input(self):
        with self.assertRaises(ValueError):
            session(self.trace,self.raw+b"DETACH-ACK:4:d:DONE",True)


if __name__=="__main__":
    unittest.main()
