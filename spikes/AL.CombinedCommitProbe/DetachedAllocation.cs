namespace AL.PtyProbe;

internal sealed partial class MemoryDiagnostic
{
    internal static ulong PrivateBytes(ProcessLease lease) => ReadPrivate(lease);
}

internal sealed record Observation(int Sequence, string Phase, int Attempt, int Error,
    int Committed, int Reserved, int Free, string Before, string After, ulong PeakJobMemoryUsed,
    ulong RootPrivateUsage, ulong ChildPrivateUsage, long SendUs, long ResponseUs, long EndUs, JobUsage Usage, int Offset, int ReplyEnd);

internal sealed class DetachedAllocation(ConPty console, JobPort port, JobObject job,
    ProcessLease root, ProcessLease child, List<Observation> points)
{
    internal void Run(int maximum)
    {
        port.Drain("startup", waitMs: 100);
        int accepted = 0;
        MemoryLoad.CheckHeadroom(host: true);
        var reservation = Exchange('m', "reserve", 0, maximum);
        if (reservation.Error != 0) throw new InvalidDataException("MEM_RESERVE failed");
        for (int attempt = 1; attempt <= maximum; attempt++)
        {
            MemoryLoad.CheckHeadroom(host: true);
            var point = Exchange('n', "commit", attempt, maximum);
            if (point.Error != 0) break;
            accepted++;
        }
        var release = Exchange('r', "release", accepted, maximum);
        if (release.Free != AddressSpace.Capacity || release.Error != 0)
            throw new InvalidDataException("Range was not freed");
        int start = console.Output.Length;
        console.Send("z");
        console.Output.Expect("EV-RECOVERED-z", start);
        port.Drain("recovered", waitMs: 100);
    }

    private Observation Exchange(char command, string phase, int attempt, int maximum)
    {
        int sequence = points.Count;
        int offset = console.Output.Length;
        port.Drain("before", sequence);
        long sendUs = port.NowUs;
        console.Send(command.ToString());
        var reply = StepReply.Receive(console.Output, offset, sequence, phase, attempt);
        int replyEnd = console.Output.Length;
        long responseUs = port.NowUs;
        int error = reply.Error;
        bool terminal = phase == "commit" && (error != 0 || attempt == maximum);
        port.Drain("response", sequence);
        if (terminal) port.Drain("grace", sequence, waitMs: 250);
        long endUs = port.NowUs;
        if (root.Exited(0) || child.Exited(0) || !job.Contains(root) ||
            !job.Contains(child) || job.Active() != 2)
            throw new InvalidDataException("Tree changed during allocation");
        var point = new Observation(sequence, phase, attempt, error, reply.Committed,
            reply.Reserved, reply.Free, reply.Before, reply.After,
            job.Settings().PeakJobMemoryUsed, MemoryDiagnostic.PrivateBytes(root),
            MemoryDiagnostic.PrivateBytes(child), sendUs, responseUs, endUs, job.Sample(), offset, replyEnd);
        points.Add(point);
        return point;
    }
}
