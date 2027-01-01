using AL.Session.Contracts;

namespace AL.Desktop;

/// <param name="Place">The session and screen, or that the terminal is in background.</param>
internal sealed record TerminalUsageRow(Guid Session, string Shell, string Name, string Place,
    double? CpuBasisPoints, ulong? CommitBytes, int? Processes, TerminalResourceSnapshot? Snapshot);

/// <summary>The rows of the running terminals, from the host's list, the readings and the owners' names.</summary>
internal static class TerminalUsageSource
{
    internal static IReadOnlyList<TerminalUsageRow> Rows(IReadOnlyList<SessionInfo> sessions, Guid generation,
        TabCpuSampler sampler, long timestamp, Func<SessionInfo, (string Name, string Place)> owner) =>
        sessions.Where(session => !session.Exited).Select(session =>
        {
            var key = new TabCpuTarget(generation, session.Id, session.StartedUtcTicks);
            var sample = sampler.Newest(key, timestamp);
            var (name, place) = owner(session);
            return new TerminalUsageRow(session.Id, session.Shell, name, place, sample?.CpuBasisPoints,
                sample?.CurrentCommitBytes, sample?.Processes, sampler.NewestSnapshot(key, timestamp));
        }).ToArray();

    internal static string Totals(IReadOnlyList<TerminalUsageRow> rows)
    {
        var parts = new List<string>();
        if (rows.Any(row => row.CpuBasisPoints is not null))
            parts.Add($"CPU {ResourceFormatting.Share(rows.Sum(row => row.CpuBasisPoints ?? 0))}");
        if (rows.Any(row => row.CommitBytes is not null))
            parts.Add($"Memory {ResourceFormatting.Bytes(rows.Aggregate(0UL, (sum, row) => sum + (row.CommitBytes ?? 0)))}");
        if (rows.Any(row => row.Processes is not null))
        {
            var processes = rows.Sum(row => row.Processes ?? 0);
            parts.Add($"{processes} {(processes == 1 ? "process" : "processes")}");
        }
        var total = "All terminals: " + (parts.Count > 0 ? string.Join(" · ", parts) : "—");
        var missing = rows.Count(row => row.CpuBasisPoints is null || row.CommitBytes is null || row.Processes is null);
        return missing > 0 ? $"{total} ({missing} of {rows.Count} not measured)" : total;
    }
}
