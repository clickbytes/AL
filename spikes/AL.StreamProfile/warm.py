"""One disposable queue as a first-use control, preserving the original data path."""
import json
from pathlib import Path
import tempfile
import sys
import detail
import stage


def build(work, target, variant):
    work.mkdir()
    project=detail.instrument(work)
    if variant=="warm":
        stage.patch(project,"Program.cs","        await transport.Serve", """        Warm();
        await transport.Serve""")
        stage.patch(project,"Program.cs","        var trial = new Trial", """        if (!pipe) Warm();
        var trial = new Trial""")
        with (project/"Program.cs").open("a") as out:
            out.write("""
static void Warm()
{
    var q=System.Threading.Channels.Channel.CreateBounded<byte[]>(
        new System.Threading.Channels.BoundedChannelOptions(4) { SingleReader=true, SingleWriter=true });
    if (!q.Writer.TryComplete()) throw new InvalidOperationException("Warm queue");
}
""")
    exe=stage.publish(work,project)
    stage.record(project,exe,target/(variant+".json"))
    return exe


def order():
    for i in range(5):
        for mode in (("local","pipe") if i%2==0 else ("pipe","local")):
            for variant in (("warm","cold") if (i%2==0)==(mode=="pipe") else ("cold","warm")):
                yield f"{i+1}-{mode}-{variant}.json",mode,variant


if __name__=="__main__":
    target=Path(sys.argv[1])
    target.mkdir()
    with tempfile.TemporaryDirectory(prefix="al-pairs-") as tmp:
        programs={v:build(Path(tmp)/v,target,v) for v in ("cold","warm")}
        for name,mode,variant in order():
            stage.measure(programs[variant],mode,30,target/name)
