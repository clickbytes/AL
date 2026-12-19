"""Run or replay the same external wire tests on both published Windows variants."""
from pathlib import Path
import hashlib
import json
import os
import subprocess
import sys
import tempfile
import shutil
import xml.etree.ElementTree as ET
from cases import cases

ROOT=Path(__file__).resolve().parents[2]


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def sources():
    modules = {"AL.Contracts", "AL.Modules.Core", "AL.Runtime"}
    projects = [ROOT / element.attrib["Path"] for element in ET.parse(ROOT / "AL.slnx").iter("Project")]
    runtime = [project for project in projects if project.stem in modules]
    if len(runtime) != len(modules) or {p.stem for p in runtime if p.is_file()} != modules:
        raise ValueError("Missing or duplicate runtime project in AL.slnx")
    roots = [project.parent for project in runtime]
    shared = ("AL.slnx", "global.json", "src/Directory.Build.props", "src/Directory.Packages.props")
    return {name:digest(ROOT/name) for name in shared} | {p.relative_to(ROOT).as_posix():digest(p)
            for d in (*roots, ROOT/"tests/PublishedAot")
            for p in sorted(d.rglob("*")) if p.suffix in (".cs",".csproj",".py")
            and not {"obj","bin"}.intersection(p.parts)}


def run(managed,native,destination):
    destination.mkdir()
    with tempfile.TemporaryDirectory(prefix="al-published-") as work:
        single=Path(work)/native.name
        shutil.copyfile(native,single)
        manifest=dict(inputs=sources(),managed={p.name:digest(p) for p in sorted(managed.parent.iterdir())
                                               if p.is_file()},aot=digest(single),aotBytes=single.stat().st_size)
        if manifest["aot"]!=digest(native) or manifest["aot"]==digest(managed):
            raise ValueError("Unexpected deployment")
        (destination/"manifest.json").write_text(json.dumps(manifest,indent=2))
        env=os.environ.copy()
        env.update(DOTNET_ROOT=work,DOTNET_ROOT_X64=work)
        with (destination/"output.jsonl").open("x", encoding="utf-8") as out:
            for c in cases():
                data=dict(name=c.name,stdin=hashlib.sha256(c.raw).hexdigest())
                for key,exe in (("managed",managed),("aot",single)):
                    p=subprocess.run([exe,*c.args],capture_output=True,timeout=10,input=c.raw,
                                     cwd=work,env=env if key=="aot" else None)
                    data[key]=dict(exit=p.returncode,out=p.stdout.decode(),err=p.stderr.decode())
                print(json.dumps(data),file=out,flush=True)
        if list(Path(work).iterdir())!=[single]:
            raise ValueError("Unexpected files alongside native binary")


def verify(folder):
    manifest=json.loads((folder/"manifest.json").read_bytes())
    recorded=folder/"snapshot.json"
    if recorded.exists():
        archive=json.loads(recorded.read_bytes())
        inputs={k:hashlib.sha256(v.encode("utf-8")).hexdigest() for k,v in archive.items()}
        print("Checking archived sources, not the current workspace")
    else:
        inputs=sources()
    if manifest["inputs"]!=inputs:
        raise ValueError("Different source files")
    rows=[json.loads(line) for line in (folder/"output.jsonl").read_bytes().splitlines()]
    failures=[]
    for row,c in zip(rows,cases(),strict=True):
        expected=json.dumps(c.expected,separators=(",",":"))+"\r\n"
        want=dict(exit=c.exit,out=expected if not c.exit else "",err=expected if c.exit else "")
        if (row["name"]!=c.name or row["stdin"]!=hashlib.sha256(c.raw).hexdigest() or
                row["managed"]!=row["aot"] or row["managed"]!=want):
            failures.append((c.name,row["managed"],row["aot"],want))
    if failures:
        raise ValueError(f"{len(failures)} failures: {failures[:3]}")
    print(f"PASS {len(rows)} pairs, {len(rows)*2} process results, exact stdout/stderr and exit")


if __name__=="__main__":
    if len(sys.argv)==4:
        run(Path(sys.argv[1]).resolve(strict=True),Path(sys.argv[2]).resolve(strict=True),Path(sys.argv[3]))
    elif len(sys.argv)!=2:
        raise SystemExit("verify_runtime.py [MANAGED_EXE NATIVE_EXE] REPORT_DIRECTORY")
    verify(Path(sys.argv[-1]))
