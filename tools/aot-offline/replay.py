"""Recheck the specific Windows Sandbox runs from IT-0008B without launching a guest."""
import json
from pathlib import Path
import uuid

EVIDENCE = Path(__file__).resolve().parents[2] / "docs/evidence"
ROOT = EVIDENCE / "IT-0008B/aot"
DIGEST = "60D050E70E2E916A693F2E580F269BB3EE5145C133AEF7FD3E13A393DB8A207F"
GOOD = '{"Columns":80,"Rows":24}'
BAD = '{"Columns":0,"Rows":24}'


def need(valid, field):
    if not valid:
        raise ValueError(field)


def verify(d, image, ok):
    need(d["image"]==image and d["architecture"]=="AMD64", "guest")
    need(d["powerShell"].startswith("5.1."), "guest shell")
    for field in ("expectedSha256", "actualSha256", "stagedSha256"):
        need(d[field].upper()==DIGEST, field)
    env = d["runtime"]
    need(env["sharedRuntimeObserved"] is False and env["dotnetOnPath"] is False, "runtime")
    need(env["variables"]==env["registry"]==[], "runtime settings")
    need(env["folders"]==[dict(root=name, host=False, versions=[])
                          for name in ("ProgramFiles","ProgramFilesX86","User","Local")], "host folders")
    outcomes = [(0,"cells=1920 overflow=rejected reuse=ok reflection=off\r\n",""),
                (2,"","invalid_grid\r\n")] if ok else [(2,"","invalid_json\r\n")]*2
    for case, text, (code, out, err) in zip(d["cases"], (GOOD, BAD), outcomes, strict=True):
        need(case["input"]==text and case["exitCode"]==code and case["matched"] is ok, "contract")
        need(case["stdout"]==out and case["stderr"]==err, "streams")
    need(d["result"]==("CASES_MATCH" if ok else "CASE_MISMATCH"), "result")
    need(d["gate"]=="AOT-01 OPEN", "harness gate")


def main():
    need("exe sha256 "+DIGEST.lower() in (EVIDENCE/"IT-0002/review-aot.log").read_text(), "build")
    seen=set()
    for i in range(1,4):
        folder=ROOT/f"attempt-{i:02}"
        image=json.loads((folder/"image.json").read_bytes())
        need(image["kind"]=="fresh-image" and image["build"]=="19041.6937", "image")
        seen.add(uuid.UUID(image["imageId"]))
        verify(json.loads((folder/"report.json").read_bytes()), image, i!=1)
        need((folder/"complete.txt").read_text("utf-8-sig").strip()==str(int(i==1)), "completion")
        if i==2:
            verify(json.loads((folder/"default.json").read_bytes()), image, False)
            for name, prefix in [("default",b"\xef\xbb\xbf"),("after",b"")]:
                r=json.loads((folder/f"input-{name}.json").read_bytes())
                need(r["codePage"]==65001 and r["exitCode"]==0 and r["stderr"]=="", "observer")
                need(r["preamble"]==prefix.hex("-").upper() and
                     r["intent"]==GOOD.encode().hex().upper(), "intent")
                need(r["stdout"]=="cp=437 hex="+(prefix+GOOD.encode()).hex().upper()+"\r\n", "bytes")
    need(len(seen)==3, "guest identifiers")
    print("PASS 3 distinct guest IDs, 4 reports, 8 cases, 2 byte traces, pinned executable SHA-256")


if __name__=="__main__":
    main()
