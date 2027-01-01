using AL.Desktop;
using AL.Session.Contracts;

internal static class ResourceFormattingChecks
{
    public static void Run()
    {
        Check(ResourceFormatting.Percent(1), "0.01%");
        Check(ResourceFormatting.Cpu(ResourceReading<int>.Known(375)), "3.75%");
        Check(ResourceFormatting.Cpu(ResourceReading<int>.Known(500)), "5%");
        Check(ResourceFormatting.Memory(ResourceReading<ulong>.Known(34918400)), "33.3 MiB");
        Check(ResourceFormatting.Memory(ResourceReading<ulong>.Known(1024)), "1 KiB");
        Check(ResourceFormatting.Duration(ResourceReading<long>.Known(4687500)), "469 ms");
        Check(ResourceFormatting.Duration(ResourceReading<long>.Known(900000000)), "1 min 30 s");
        Check(ResourceFormatting.Count(ResourceReading<int>.Known(0)), "0");
        Check(ResourceFormatting.Cpu(null), "Unavailable");
        Check(ResourceFormatting.Cpu(ResourceReading<int>.Unsupported), "Unsupported");
        Check(ResourceFormatting.Cpu(new ResourceReading<int>(ResourceReadingState.Unconfigured, null)), "No limit");
        Check(ResourceFormatting.Share(750), "7.5 %");
        var limited = TerminalResourceSnapshot.Unsupported with
        {
            LocalCpuBasisPoints = ResourceReading<int>.Known(500),
            AncestorCpuBasisPoints = ResourceReading<int>.Known(400),
            LocalMemoryBytes = ResourceReading<ulong>.Known(1UL << 30),
            LocalProcesses = ResourceReading<int>.Known(16)
        };
        Check(string.Join("; ", LimitSummary.Of(limited).Cpu, LimitSummary.Of(limited).Memory,
            LimitSummary.Of(limited).Processes),
            "Use at most 4 % of the processor; At most 1 GiB of memory; At most 16 processes");
        var unset = TerminalResourceSnapshot.Unsupported with
        {
            LocalCpuBasisPoints = new(ResourceReadingState.Unconfigured, null),
            LocalMemoryBytes = new(ResourceReadingState.Unconfigured, null),
            LocalProcesses = new(ResourceReadingState.Unconfigured, null)
        };
        Check(LimitSummary.Of(unset).Cpu ?? "", "No limit");
        Check(LimitSummary.Of(TerminalResourceSnapshot.Unsupported).Cpu ?? "", "");
        Console.WriteLine("PASS resource display percentages, binary memory, duration and missing states");
    }

    private static void Check(string actual, string expected)
    {
        if (actual != expected) throw new InvalidOperationException($"Expected {expected}, got {actual}.");
    }
}
