using System.Globalization;
using System.Text;

namespace AL.Desktop;

// Formats results as plain text for a terminal.
internal static class BenchReport
{
    internal const int Width = 100;
    private const int GroupWidth = 9, MetricWidth = 33, ValueWidth = 10, UnitWidth = 8, StatusWidth = 6;
    private static readonly int ChangeWidth = Width - (GroupWidth + MetricWidth + ValueWidth + UnitWidth + StatusWidth + 5);

    // One table per result (metric, value, unit, status, change against the previous run when available).
    // Plain ASCII text (no ANSI), lines at most 100 columns, safe to print with type / Get-Content.
    internal static string Format(IReadOnlyList<BenchResult> results, IReadOnlyList<BenchResult>? previous)
    {
        if (results.Count == 0) return "No benchmark results.\n";
        var text = new StringBuilder();
        foreach (var result in results)
        {
            if (text.Length > 0) text.Append('\n');
            Section(text, result, Match(result, previous));
        }
        return text.ToString();
    }

    private static BenchResult? Match(BenchResult result, IReadOnlyList<BenchResult>? previous) =>
        previous?.FirstOrDefault(other => other.RunId != result.RunId && other.Skipped is null &&
            other.Profile == result.Profile && DevShells.Classify(other.Shell) == DevShells.Classify(result.Shell));

    private static void Section(StringBuilder text, BenchResult result, BenchResult? baseline)
    {
        text.Append(new string('=', Width)).Append('\n');
        Wrap(text, $"Terminal: {result.Terminal}");
        Wrap(text, $"Shell: {result.Shell} | Profile: {result.Profile} | Started: " +
            $"{result.Started.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)} | " +
            $"Elapsed: {result.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)} s | Run: {result.RunId.ToString("N")[..8]}");
        if (result.Skipped is { } skipped)
        {
            Wrap(text, "Skipped: " + skipped);
            return;
        }
        Wrap(text, baseline is null
            ? "Compared with: no earlier run of this shell and profile."
            : $"Compared with: run {baseline.RunId.ToString("N")[..8]} of " +
              baseline.Started.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        text.Append('\n');
        Header(text);
        foreach (var metric in result.Metrics)
            Row(text, metric, baseline?.Metrics.FirstOrDefault(other => other.Group == metric.Group && other.Name == metric.Name));
        Notes(text, result.Metrics);
        Summary(text, result.Metrics);
    }

    private static void Header(StringBuilder text)
    {
        text.Append(Line("Group", "Metric", "Value".PadLeft(ValueWidth), "Unit", "Status", "Change")).Append('\n');
        text.Append(new string('-', Width)).Append('\n');
    }

    private static void Row(StringBuilder text, BenchMetric metric, BenchMetric? baseline)
    {
        var missing = BenchMetrics.IsNotAvailable(metric);
        text.Append(Line(metric.Group, metric.Name, (missing ? "n/a" : FormatNumber(metric.Value)).PadLeft(ValueWidth),
            missing ? "-" : metric.Unit, StatusText(metric.Status), missing ? "" : Change(metric, baseline))).Append('\n');
    }

    private static string Line(string group, string name, string value, string unit, string status, string change) =>
        string.Join(' ', Fit(group, GroupWidth), Fit(name, MetricWidth), Fit(value, ValueWidth), Fit(unit, UnitWidth),
            Fit(status, StatusWidth), Fit(change, ChangeWidth)).TrimEnd();

    private static string Change(BenchMetric metric, BenchMetric? baseline)
    {
        if (baseline is null || BenchMetrics.IsNotAvailable(baseline)) return "-";
        var delta = metric.Value - baseline.Value;
        var text = Signed(delta);
        if (Math.Abs(baseline.Value) > 1e-9)
            text += $" ({(delta / Math.Abs(baseline.Value) * 100).ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture)}%)";
        return text;
    }

    private static string Signed(double value) =>
        value == 0 ? "0" : (value > 0 ? "+" : "-") + FormatNumber(Math.Abs(value));

    internal static string FormatNumber(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) return "n/a";
        var magnitude = Math.Abs(value);
        var format = value == Math.Round(value) || magnitude >= 1000 ? "F0" : magnitude >= 100 ? "F1" : magnitude >= 1 ? "F2" : "F3";
        return value.ToString(format, CultureInfo.InvariantCulture);
    }

    private static string StatusText(BenchStatus status) => status switch
    {
        BenchStatus.Pass => "PASS",
        BenchStatus.Warn => "WARN",
        BenchStatus.Fail => "FAIL",
        _ => "info"
    };

    private static void Notes(StringBuilder text, IReadOnlyList<BenchMetric> metrics)
    {
        var missing = metrics.Where(BenchMetrics.IsNotAvailable).ToArray();
        if (missing.Length == 0) return;
        text.Append('\n').Append("Not available:\n");
        foreach (var metric in missing)
            Wrap(text, $"- {metric.Group} / {metric.Name}: {BenchMetrics.Reason(metric)}", "  ");
    }

    private static void Summary(StringBuilder text, IReadOnlyList<BenchMetric> metrics)
    {
        var measured = metrics.Where(metric => !BenchMetrics.IsNotAvailable(metric)).ToArray();
        int Count(BenchStatus status) => measured.Count(metric => metric.Status == status);
        text.Append('\n').Append($"Summary: {Count(BenchStatus.Pass)} PASS, {Count(BenchStatus.Warn)} WARN, " +
            $"{Count(BenchStatus.Fail)} FAIL, {Count(BenchStatus.Info)} info, {metrics.Count - measured.Length} n/a\n");
    }

    // ASCII only and no control characters; wide text is cut with "..".
    private static string Fit(string value, int width)
    {
        var clean = Clean(value);
        if (clean.Length > width) clean = clean[..Math.Max(0, width - 2)] + "..";
        return clean.PadRight(width);
    }

    internal static string Clean(string? value)
    {
        var text = new StringBuilder(value?.Length ?? 0);
        foreach (var character in value ?? "")
            text.Append(character is >= ' ' and <= '~' ? character : character == '\u00b7' ? '-' : char.IsControl(character) ? ' ' : '?');
        return text.ToString();
    }

    // Appends text word-wrapped to the report width; continuation lines get the indent.
    private static void Wrap(StringBuilder text, string value, string indent = "")
    {
        var line = new StringBuilder(indent);
        foreach (var word in Clean(value).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            for (var rest = word; rest.Length > 0;)
            {
                var separator = line.Length > indent.Length ? 1 : 0;
                if (line.Length + separator + rest.Length <= Width)
                {
                    if (separator == 1) line.Append(' ');
                    line.Append(rest);
                    break;
                }
                if (line.Length > indent.Length)
                {
                    text.Append(line).Append('\n');
                    line.Clear().Append(indent);
                    continue;
                }
                // A single word longer than a line is split.
                var take = Width - indent.Length;
                line.Append(rest[..take]);
                rest = rest[take..];
                text.Append(line).Append('\n');
                line.Clear().Append(indent);
            }
        }
        if (line.Length > indent.Length) text.Append(line).Append('\n');
    }
}
