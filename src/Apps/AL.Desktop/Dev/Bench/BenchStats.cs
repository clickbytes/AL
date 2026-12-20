namespace AL.Desktop;

// Distribution of one series of measurements.
internal readonly record struct StatSummary(int Count, double Min, double Mean, double Median, double P95, double P99, double Max)
{
    internal static StatSummary Empty => new(0, 0, 0, 0, 0, 0, 0);
}

// Pure statistics for the benchmark: percentiles, summaries and trends.
internal static class BenchStats
{
    // Nearest-rank percentile (p in 0..100) of an unsorted series; 0 for an empty series.
    internal static double Percentile(IReadOnlyList<double> values, double p)
    {
        if (values.Count == 0) return 0;
        var sorted = values.OrderBy(value => value).ToArray();
        return PercentileSorted(sorted, p);
    }

    private static double PercentileSorted(double[] sorted, double p)
    {
        var rank = (int)Math.Ceiling(Math.Clamp(p, 0, 100) / 100 * sorted.Length);
        return sorted[Math.Clamp(rank, 1, sorted.Length) - 1];
    }

    internal static StatSummary Summarize(IReadOnlyList<double> values)
    {
        if (values.Count == 0) return StatSummary.Empty;
        var sorted = values.OrderBy(value => value).ToArray();
        return new(sorted.Length, sorted[0], sorted.Average(), PercentileSorted(sorted, 50),
            PercentileSorted(sorted, 95), PercentileSorted(sorted, 99), sorted[^1]);
    }

    // Least-squares slope of value over time, scaled to units per minute. Needs two samples at different times.
    internal static double? SlopePerMinute(IReadOnlyList<(double Seconds, double Value)> samples)
    {
        if (samples.Count < 2) return null;
        var meanX = samples.Average(sample => sample.Seconds);
        var meanY = samples.Average(sample => sample.Value);
        var variance = samples.Sum(sample => (sample.Seconds - meanX) * (sample.Seconds - meanX));
        if (variance <= 0) return null;
        var covariance = samples.Sum(sample => (sample.Seconds - meanX) * (sample.Value - meanY));
        return covariance / variance * 60;
    }

    // Milliseconds between two Stopwatch timestamps.
    internal static double Milliseconds(long from, long to) => System.Diagnostics.Stopwatch.GetElapsedTime(from, to).TotalMilliseconds;
}
