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
        Check(ResourceFormatting.Cpu(new ResourceReading<int>(ResourceReadingState.Unconfigured, null)), "Not set");
        Console.WriteLine("PASS resource display percentages, binary memory, duration and missing states");
    }

    private static void Check(string actual, string expected)
    {
        if (actual != expected) throw new InvalidOperationException($"Expected {expected}, got {actual}.");
    }
}
