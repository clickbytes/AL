"""Second-stage timing markers in the producer's monotonic clock domain."""
import sys
import tempfile
from pathlib import Path
import stage

sys.path.insert(0,str(stage.SRC))


def instrument(work):
    project=stage.stage(work)
    stage.patch(project,"Feed.cs","    public int Position", """    public long AcceptedAt, Closing, Closed, Flushed;

    public int Position""")
    stage.patch(project,"Feed.cs","Volatile.Write(ref accepted, seq + 1);","""if (seq+1 == config.Frames) AcceptedAt = Stopwatch.GetTimestamp();
                Volatile.Write(ref accepted, seq + 1);""")
    stage.patch(project,"Feed.cs","finally { queue.Writer.TryComplete(); }","""finally
        {
            Closing = Stopwatch.GetTimestamp();
            queue.Writer.TryComplete();
            Closed = Stopwatch.GetTimestamp();
        }""")
    stage.patch(project,"Feed.cs","await stream.WriteAsync(await Take(token), token);","""await stream.WriteAsync(await Take(token), token);
        Flushed = Stopwatch.GetTimestamp();""")
    stage.patch(project,"Producer.cs","double Check);","double Check, double[][] Timings);")
    stage.patch(project,"Producer.cs","bool ready = running.IsCompleted;","""long start = Stopwatch.GetTimestamp();
                bool ready = running.IsCompleted;""")
    stage.patch(project,"Producer.cs","watch.Elapsed.TotalMilliseconds - collected);","""watch.Elapsed.TotalMilliseconds - collected,
                    Feeds.Select(f => new[]{f.AcceptedAt,f.Closing,f.Closed,f.Flushed}
                        .Select(t => t==0 ? 0 : (t-start)*1000.0/Stopwatch.Frequency).ToArray()).ToArray());""")
    return project


if __name__=="__main__":
    with tempfile.TemporaryDirectory(prefix="al-detail-") as tmp:
        target=Path(sys.argv[1])
        target.mkdir()
        work=Path(tmp)
        project=instrument(work)
        exe=stage.publish(work,project)
        stage.record(project,exe,target/"build.json")
        for i,m in enumerate(("local","pipe","pipe","local"),1):
            stage.measure(exe,m,30,target/f"{i}-{m}.json")
