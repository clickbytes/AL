using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>The limits that a terminal has now, as the host reads them from Windows.</summary>
internal static class InForceLimits
{
    /// <summary>Null when one of them cannot be read: an unknown reading could hide a limit.</summary>
    internal static TerminalJobLimits? Of(TerminalResourceSnapshot? snapshot) =>
        snapshot is not null &&
        TryRead(snapshot.LocalCpuBasisPoints, out var cpu) &&
        TryRead(snapshot.LocalMemoryBytes, out var memory) &&
        TryRead(snapshot.LocalProcesses, out var processes)
            ? new(cpu, memory, processes) : null;

    // A reading is a value, or it says that there is no limit. Anything else says nothing.
    private static bool TryRead<T>(ResourceReading<T> reading, out T? value) where T : struct
    {
        value = reading.State == ResourceReadingState.Known ? reading.Value : null;
        return reading.State == ResourceReadingState.Unconfigured || value is not null;
    }
}
