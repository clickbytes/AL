namespace AL.Desktop;

// Builds metrics and judges them against thresholds. A not-available metric has NaN as value and its reason as unit.
internal static class BenchMetrics
{
    internal const string NotAvailablePrefix = "n/a: ";

    internal static BenchMetric Info(string group, string name, double value, string unit) =>
        new(group, name, value, unit);

    // Lower is better: up to pass is PASS, up to warn is WARN, above is FAIL.
    internal static BenchMetric Lower(string group, string name, double value, string unit, double pass, double warn) =>
        new(group, name, value, unit, Judge(value, pass, warn), pass);

    internal static BenchStatus Judge(double value, double pass, double warn) =>
        double.IsNaN(value) ? BenchStatus.Info
        : value <= pass ? BenchStatus.Pass
        : value <= warn ? BenchStatus.Warn
        : BenchStatus.Fail;

    internal static BenchMetric NotAvailable(string group, string name, string reason) =>
        new(group, name, double.NaN, NotAvailablePrefix + reason);

    internal static bool IsNotAvailable(BenchMetric metric) => double.IsNaN(metric.Value);

    // The reason of a not-available metric (empty for a measured one).
    internal static string Reason(BenchMetric metric) =>
        !IsNotAvailable(metric) ? "" :
        metric.Unit.StartsWith(NotAvailablePrefix, StringComparison.Ordinal) ? metric.Unit[NotAvailablePrefix.Length..] : metric.Unit;
}
