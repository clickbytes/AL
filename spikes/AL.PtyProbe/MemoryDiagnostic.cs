using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace AL.PtyProbe;

internal sealed record AllocationPoint(int Attempt, int Error, ulong PeakJobMemoryUsed,
    ulong RootPrivateUsage, ulong ChildPrivateUsage);

internal sealed partial class MemoryDiagnostic
{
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

    public List<AllocationPoint> Points { get; } = [];

    private static ulong ReadPrivate(ProcessLease process)
    {
        var bytes = (uint)Marshal.SizeOf<MemoryCounters>();
        var memory = new MemoryCounters { Size = bytes };
        if (K32GetProcessMemoryInfo(process.Handle, ref memory, bytes) == 0)
            throw new Win32Exception();
        return memory.PrivateUsage;
    }

    internal static void Pause(int attempt, int error)
    {
        Console.WriteLine($"AL-STEP:{error}:{attempt}:WAIT");
        if (Console.ReadKey(intercept: true).KeyChar != 'n')
            throw new InvalidDataException("Unexpected acknowledgement");
    }

    internal void Measure(ConPty console, JobObject job, ProcessLease root, ProcessLease child)
    {
        int offset = 0;
        for (int attempt = 0; attempt <= 52; attempt++)
        {
            console.Output.Expect($":{attempt}:WAIT", offset);
            var data = console.Output.Snapshot();
            var text = Encoding.ASCII.GetString(data.AsSpan(offset));
            int start = text.IndexOf("AL-STEP:", StringComparison.Ordinal);
            if (start < 0) throw new InvalidDataException("Missing allocation observation");
            int error = int.Parse(text[start..].Split(':')[1]);
            Points.Add(new(attempt, error, job.Settings().PeakJobMemoryUsed,
                ReadPrivate(root), ReadPrivate(child)));
            offset = data.Length;
            console.Send("n");
            if (error != 0) break;
        }
    }
}
