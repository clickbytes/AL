using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace AL.PtyProbe;

internal sealed record Observation(string Phase, int Attempt, int Error,
    int Committed, int Reserved, int Free, ulong PeakJobMemoryUsed,
    ulong RootPrivateUsage, ulong ChildPrivateUsage);

// Same owner-side contract as the baseline, with additional reserve and release barriers.
internal sealed partial class MemoryDiagnostic
{
    internal const string Selector = "AL_RESERVE_VARIANT";
    internal static string CurrentVariant() => Environment.GetEnvironmentVariable(Selector) switch
    {
        "A" => "A",
        "B" => "B",
        _ => throw new InvalidDataException("Unknown variant")
    };

    public string Variant { get; } = CurrentVariant();
    public int PageBytes => Environment.SystemPageSize;
    public List<Observation> Points { get; } = [];

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryCounters
    {
        internal uint Size;
        private uint faults;
        private nuint peakWorkingSet, workingSet, peakPaged, paged, peakNonPaged, nonPaged;
        private nuint pageFile, peakPageFile;
        internal nuint PrivateUsage;
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial int K32GetProcessMemoryInfo(SafeProcessHandle process,
        ref MemoryCounters counters, uint bytes);

    private static ulong ReadPrivate(ProcessLease lease)
    {
        uint bytes = (uint)Marshal.SizeOf<MemoryCounters>();
        var memory = new MemoryCounters { Size = bytes };
        if (K32GetProcessMemoryInfo(lease.Handle, ref memory, bytes) == 0)
            throw new Win32Exception();
        return memory.PrivateUsage;
    }

    internal void Measure(ConPty console, JobObject job, ProcessLease root, ProcessLease child)
    {
        int offset = 0;
        for (int i = 0; i < AddressSpace.Blocks + 3; i++)
        {
            console.Output.Expect(":WAIT", offset);
            var data = console.Output.Snapshot();
            var text = Encoding.ASCII.GetString(data.AsSpan(offset));
            int start = text.IndexOf("RS:", StringComparison.Ordinal);
            if (start < 0) throw new InvalidDataException("Missing page observation");
            var fields = text[start..].Split(':');
            if (fields[1] != Variant || !fields[8].StartsWith("WAIT", StringComparison.Ordinal))
                throw new InvalidDataException("Unexpected variant or marker");
            if (job.Active() != 2 || !job.Contains(root) || !job.Contains(child) ||
                root.Exited(0) || child.Exited(0))
                throw new InvalidDataException("Lost ownership during measurement");

            Points.Add(new(fields[2], int.Parse(fields[3]), int.Parse(fields[4]),
                int.Parse(fields[5]), int.Parse(fields[6]), int.Parse(fields[7]),
                job.Settings().PeakJobMemoryUsed, ReadPrivate(root), ReadPrivate(child)));
            offset = data.Length;
            console.Send("n");
            if (fields[2] == "released") return;
        }
        throw new InvalidDataException("No release observation");
    }
}
