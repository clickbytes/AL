namespace AL.Desktop;

// Shared shapes of the terminal benchmark. The engine (Dev/Bench/*) fills them, the commands show them.

internal enum BenchProfile { Quick, Standard, Soak }

internal static class BenchProfiles
{
    internal static TimeSpan Duration(BenchProfile profile) => profile switch
    {
        BenchProfile.Quick => TimeSpan.FromSeconds(10),
        BenchProfile.Standard => TimeSpan.FromSeconds(30),
        _ => TimeSpan.FromSeconds(60)
    };
}

internal enum BenchStatus { Info, Pass, Warn, Fail }

// One measured value. Threshold is the limit it is judged against (null = informational).
internal sealed record BenchMetric(string Group, string Name, double Value, string Unit,
    BenchStatus Status = BenchStatus.Info, double? Threshold = null, double? Baseline = null);

// The result for one terminal in one run.
internal sealed record BenchResult(Guid RunId, string Terminal, string Shell, BenchProfile Profile,
    DateTimeOffset Started, TimeSpan Elapsed, IReadOnlyList<BenchMetric> Metrics, string? Skipped = null);

// How a multi-terminal run executes and where the text report goes.
internal enum BenchScope { ThisTerminal, ScreenSequential, ScreenParallel }
internal enum BenchReportPlacement { EachTerminal, OneTerminal }
