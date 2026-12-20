namespace AL.Desktop;

// Idle is the helper's own mode: the child processes of a Processes run just wait for the stop signal.
internal enum StressKind { Cpu, Memory, Processes, Idle }

// One stress run. Percent is a share of the whole host CPU (all logical processors = 100%).
internal sealed record StressSpec(StressKind Kind, string RunId, int Seconds, int Percent = 0, int Mib = 0,
    int Count = 0, string? StopDirectory = null)
{
    internal ulong Bytes => (ulong)Mib << 20;
}

// Hard ceilings. Values above them are rejected, never clamped.
internal static class StressCeilings
{
    internal const int Percent = 80;
    internal const int Seconds = 60;
    internal const int Mib = 1024;
    internal const int Processes = 64;
    internal const int RunIdLength = 32;
}

// Limits the terminal's job reports for itself (null = none configured).
internal sealed record StressObservedLimits(ulong? MemoryBytes = null, int? Processes = null);
