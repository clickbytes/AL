using System.Text;

namespace AL.PtyProbe;

internal sealed partial class MemoryDiagnostic
{
    internal static ulong PrivateBytes(ProcessLease lease) => ReadPrivate(lease);
}

internal sealed record Observation(int Sequence, string Phase, int Attempt, int Error,
    int Committed, int Reserved, int Free, string Before, string After, ulong PeakJobMemoryUsed,
    ulong RootPrivateUsage, ulong ChildPrivateUsage, long SendUs, long ResponseUs, long EndUs, JobUsage Usage);

internal sealed class AllocationTrace(ConPty console, JobPort port, JobObject job,
    ProcessLease root, ProcessLease child, List<Observation> points)
{
    internal void Run(int maximum)
    {
        port.Drain("startup", waitMs: 100);
        int accepted = 0;
        var reservation = Exchange('g', "reserve", 0, maximum);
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
        console.Output.Expect(":WAIT", offset);
        long responseUs = port.NowUs;
        var data = console.Output.Snapshot();
        var text = Encoding.ASCII.GetString(data.AsSpan(offset));
        int start = text.IndexOf("EV:", StringComparison.Ordinal);
        if (start < 0) throw new InvalidDataException("Missing allocation observation");
        var fields = text[start..].Split(':');
        if (fields[1] != phase || int.Parse(fields[2]) != attempt ||
            !fields[9].StartsWith("WAIT", StringComparison.Ordinal))
            throw new InvalidDataException("Unexpected step");

        int error = int.Parse(fields[3]);
        bool terminal = phase == "commit" && (error != 0 || attempt == maximum);
        port.Drain("response", sequence);
        if (terminal) port.Drain("grace", sequence, waitMs: 250);
        long endUs = port.NowUs;
        if (root.Exited(0) || child.Exited(0) || !job.Contains(root) ||
            !job.Contains(child) || job.Active() != 2)
            throw new InvalidDataException("Tree changed during allocation");
        var point = new Observation(sequence, phase, attempt, error, int.Parse(fields[4]),
            int.Parse(fields[5]), int.Parse(fields[6]), fields[7], fields[8],
            job.Settings().PeakJobMemoryUsed, MemoryDiagnostic.PrivateBytes(root),
            MemoryDiagnostic.PrivateBytes(child), sendUs, responseUs, endUs, job.Sample());
        points.Add(point);
        return point;
    }
}
