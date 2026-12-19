using AL.PtyProbe;

namespace AL.LiveIpcProbe;

internal sealed record Cleanup(uint Exit, uint ActiveAfter, bool SameIdentity);
internal sealed record TerminalStart(PidCheck Process, JobSettings Settings, uint Active, byte[] Seed);

internal sealed class TerminalSession : IDisposable
{
    private readonly JobObject job;
    private readonly ConPty console;
    private readonly ConsoleProcess tui;
    private int sequence;
    private Cleanup? last;
    public TerminalStart Start { get; }
    public byte[] Transcript => console.Output.Snapshot();

    public TerminalSession(string history)
    {
        job = new JobObject(1);
        try
        {
            job.Apply(500, 384 * 1024 * 1024);
            console = new ConPty(90, 24);
            try
            {
                tui = console.LaunchSuspended(Environment.ProcessPath!, "tui");
                try
                {
                    Start = Admit(history);
                }
                catch { tui.Dispose(); throw; }
            }
            catch { console.Dispose(); throw; }
        }
        catch { job.Dispose(); throw; }
    }

    private TerminalStart Admit(string history)
    {
        var assignment = job.Assign(tui.Lease, queryOnly: false);
        if (!assignment.Success) throw new System.ComponentModel.Win32Exception(assignment.Error);
        var settings = job.Settings();
        var active = job.Active();
        if (!job.Contains(tui.Lease) || active != 1 ||
            settings is not { MaxProcesses: 1, KillOnClose: true, HardCap: true, CpuRate: 500, CommitBytes: 402653184 })
            throw new InvalidDataException("Pre-resume limits or membership");
        var identity = PidHistory.Observe(tui.Lease, history);
        if (!identity.AcceptedCurrent || identity.Reused && !identity.RejectedPrior)
            throw new InvalidDataException("Identity guard");
        if (tui.Resume() != 1) throw new InvalidDataException("Unexpected suspend count");
        console.Output.Expect($"LIVE-READY:{tui.Pid}:90x24:GO", 0);
        return new(identity, settings, active, console.Output.Snapshot());
    }

    public int Resize(short width, short height)
    {
        if (width is < 80 or > 128 || height is < 24 or > 48)
            throw new ArgumentOutOfRangeException(nameof(width));
        int offset = console.Output.Length;
        console.Resize(width, height);
        console.Send("k");
        try { console.Output.Expect($"LIVE-SEEN:{++sequence}:{width}x{height}:OK", offset); }
        catch
        {
            var bytes = Transcript;
            Console.Error.WriteLine($"PTY-FAULT {sequence} expected={width}x{height} offset={offset} length={bytes.Length}");
            Console.Error.WriteLine(Convert.ToBase64String(bytes.AsSpan(offset)));
            throw;
        }
        return sequence;
    }

    public Cleanup Stop()
    {
        if (last != null) return last;
        bool same = job.Contains(tui.Lease) && tui.Lease.TryOperate(Start.Process.Pid,
            long.Parse(Start.Process.CreatedFileTime), () => { });
        job.Stop(79);
        var exit = tui.WaitForExit();
        var count = job.WaitForEmpty();
        if (!same || exit != 79 || count != 0) throw new InvalidDataException("Unconfirmed stop");
        return last = new(exit, count, same);
    }

    public void Dispose()
    {
        try
        {
            try { if (last == null) Console.Error.WriteLine($"Failure cleanup {Stop()}"); }
            finally { tui.Dispose(); }
        }
        finally
        {
            try { job.Dispose(); }
            finally { console.Dispose(); }
        }
    }
}
