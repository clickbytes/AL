"""Create an isolated instrumented build while preserving the original matrix sources."""
from pathlib import Path
import tempfile
import json
import hashlib
import shutil
import subprocess
import sys

ROOT=Path(__file__).resolve().parents[2]
SRC=ROOT/"spikes/AL.StreamProbe"


def patch(project, file, before, after):
    path=project/file
    text=path.read_text()
    if text.count(before)!=1:
        raise ValueError(f"{file}: expected one {before}")
    path.write_text(text.replace(before,after))


def stage(work):
    project=work/SRC.name
    project.mkdir()
    for path in SRC.glob("*.cs*"):
        shutil.copyfile(path,project/path.name)
    (work/"AL.PackedIpcProbe").mkdir()
    shutil.copyfile(SRC.parent/"AL.PackedIpcProbe/Frames.cs",work/"AL.PackedIpcProbe/Frames.cs")
    patch(project,"Producer.cs","internal sealed record Reply(",
          """internal sealed record EndCost(bool Ready, double Wait, double Collect, double Check);
internal sealed record Reply(""")
    patch(project,"Producer.cs","Sent[]? End = null);","Sent[]? End = null, EndCost? Profile = null);")
    patch(project,"Producer.cs","Sent[]? end = null;","Sent[]? end = null; EndCost? profile = null;")
    patch(project,"Producer.cs","await running.WaitAsync(ct);","""var watch = Stopwatch.StartNew();
                bool ready = running.IsCompleted;
                await running.WaitAsync(ct);
                double waited = watch.Elapsed.TotalMilliseconds;""")
    patch(project,"Producer.cs","if (end.Any(","""double collected = watch.Elapsed.TotalMilliseconds;
                if (end.Any(""")
    patch(project,"Producer.cs",'throw new InvalidDataException("Incomplete");',
          '''throw new InvalidDataException("Incomplete");
                profile = new(ready, waited, collected - waited, watch.Elapsed.TotalMilliseconds - collected);''')
    patch(project,"Producer.cs","f.Position), end);","f.Position), end, profile);")
    patch(project,"Trial.cs","List<Observation> Trace);","List<Observation> Trace, EndCost Profile);")
    patch(project,"Trial.cs","stop.Response.End!, trace);","stop.Response.End!, trace, stop.Response.Profile!);")
    return project


def publish(work,project):
    subprocess.run(["dotnet","publish",project,"-c","Release","--no-self-contained",
                    "--artifacts-path",work/"art"],check=True,capture_output=True,timeout=60)
    return work/"art/publish/AL.StreamProbe/release_win-x64/AL.StreamProbe.exe"


def measure(exe,mode,seconds,path):
    from verify import point
    cmd=[exe,mode,"32","5",str(seconds)]
    p=subprocess.run(cmd,capture_output=True,timeout=seconds+45)
    if p.stderr or p.returncode!=0:
        raise RuntimeError((p.returncode,p.stderr[:500]))
    path.write_bytes(p.stdout)
    data=json.loads(p.stdout)
    metrics=point(data,mode,32,5,seconds)
    if not metrics["fast"] or not metrics["passed"]:
        raise RuntimeError("Protocol or throughput regression")
    print(path.name, metrics["stop"],data["Sample"]["Profile"],flush=True)
    return metrics["stop"]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def record(project,exe,path):
    inputs={p.name:sha(p) for p in project.glob("*.cs*")}
    inputs["Frames.cs"]=sha(project.parent/"AL.PackedIpcProbe/Frames.cs")
    inputs["stage.py"]=sha(Path(__file__))
    path.write_text(json.dumps(dict(inputs=inputs,dll=sha(exe.with_suffix(".dll"))),indent=2))


if __name__=="__main__":
    sys.path.insert(0,str(SRC))
    with tempfile.TemporaryDirectory(prefix="al-profile-") as tmp:
        folder=Path(sys.argv[1])
        folder.mkdir()
        work=Path(tmp)
        project=stage(work)
        exe=publish(work,project)
        record(project,exe,folder/"build.json")
        results=[measure(exe,m,30,folder/f"{m}-30.json") for m in ("local","pipe")]
        if max(results)<75:
            for m in ("pipe","local"):
                measure(exe,m,90,folder/f"{m}-90.json")
