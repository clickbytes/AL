namespace AL.PtyProbe;

internal sealed record Checkpoint(string Stage, long TimeUs, int Offset, AliveProcess Root, AliveProcess Child,
    uint Active, bool RootMember, bool ChildMember, ulong RootPrivateUsage, ulong ChildPrivateUsage,
    JobUsage Usage, long Counter);

internal sealed class SessionTrace(ConPty console, JobPort port, JobObject job,
    ProcessLease root, ProcessLease child)
{
    public CpuMeasurement Cpu { get; } = new();
    public List<Checkpoint> Checks { get; } = [];
    public object? Visits { get; private set; }

    internal void Run(uint processors, int maximum, List<Observation> points)
    {
        Check("start");
        console.Send("g");
        console.Output.Expect("AL-COUNT:", 0);
        Cpu.Measure(job, console.Output, processors, 500);
        Check("measured");
        Visits = SessionClient.Exercise(root.Pid, child.Pid, Counter, Send, () =>
        {
            var before = Check("detached");
            new DetachedAllocation(console, port, job, root, child, points).Run(maximum);
            // Require a new count produced after the z response, not an earlier buffered increment.
            int offset = console.Output.Length;
            console.Output.Expect("AL-COUNT:", offset);
            RequireProgress(before.Counter);
            Check("released");
        });
        Check("finished");
    }

    private long Counter() => CpuMeasurement.LastCounter(console.Output);

    private void RequireProgress(long previous)
    {
        if (!SpinWait.SpinUntil(() => Counter() > previous, TimeSpan.FromSeconds(4)))
            throw new TimeoutException("No new counter");
    }

    private bool Send(char key)
    {
        var before = Check($"send-{key}");
        console.Send(key.ToString());
        console.Output.Expect($"AL-ACK-{key}", before.Offset);
        Check($"ack-{key}");
        return true;
    }

    private Checkpoint Check(string stage)
    {
        long counter = Counter();
        var point = new Checkpoint(stage, port.NowUs, console.Output.Length,
            AliveProcess.From(root), AliveProcess.From(child), job.Active(),
            job.Contains(root), job.Contains(child), MemoryDiagnostic.PrivateBytes(root),
            MemoryDiagnostic.PrivateBytes(child), job.Sample(), counter);
        Checks.Add(point);
        if (!point.RootMember || !point.ChildMember || point.Active != 2 || root.Exited(0) ||
            child.Exited(0) || point.Root != Checks[0].Root || point.Child != Checks[0].Child)
            throw new InvalidDataException($"Lost tree at {stage}");
        return point;
    }
}
