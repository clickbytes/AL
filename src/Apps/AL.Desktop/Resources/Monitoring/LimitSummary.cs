using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>The limits of a terminal as sentences. A sentence is null when there is nothing to say.</summary>
internal sealed record LimitSummary(string? Cpu, string? Memory, string? Processes)
{
    internal static LimitSummary Of(TerminalResourceSnapshot? snapshot)
    {
        if (snapshot is null) return new(null, null, null);
        // The group above a terminal can be tighter than the terminal's own limit.
        var cpu = Tighter(snapshot.LocalCpuBasisPoints, snapshot.AncestorCpuBasisPoints);
        var memory = Tighter(snapshot.LocalMemoryBytes, snapshot.AncestorMemoryBytes);
        var processes = Tighter(snapshot.LocalProcesses, snapshot.AncestorProcesses);
        if (cpu is null && memory is null && processes is null)
        {
            var unset = snapshot.LocalCpuBasisPoints.State == ResourceReadingState.Unconfigured &&
                snapshot.LocalMemoryBytes.State == ResourceReadingState.Unconfigured &&
                snapshot.LocalProcesses.State == ResourceReadingState.Unconfigured;
            return new(unset ? "No limit" : null, null, null);
        }
        return new(
            cpu is { } share ? $"Use at most {ResourceFormatting.Share(share)} of the processor" : null,
            memory is { } bytes ? $"At most {ResourceFormatting.Bytes(bytes)} of memory" : null,
            processes is { } count ? $"At most {count} {(count == 1 ? "process" : "processes")}" : null);
    }

    private static T? Tighter<T>(ResourceReading<T> own, ResourceReading<T> group) where T : struct, IComparable<T>
    {
        T? first = own.State == ResourceReadingState.Known ? own.Value : null;
        T? second = group.State == ResourceReadingState.Known ? group.Value : null;
        if (first is not { } a) return second;
        return second is { } b && b.CompareTo(a) < 0 ? b : a;
    }
}
