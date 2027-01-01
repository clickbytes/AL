using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed record OutputDiagnostic(TerminalLocation Location, string Message)
{
    public override string ToString() => Location.Display + "   " + Message;
}

/// <summary>Start with the same validated hit regions as the pointer. A linked or clipped path cannot reappear here.</summary>
internal static class OutputDiagnostics
{
    private const int Pages = 5;

    /// <summary>Looks at what the view shows and at up to four pages above it that are already loaded.</summary>
    /// <param name="links">The links that the program declared in this frame.</param>
    /// <param name="above">How many rows the view is above the live screen.</param>
    internal static Task<IReadOnlyList<OutputDiagnostic>> ScanAsync(TerminalFrame? frame, TerminalLink[]? links,
        int above) => Task.Run<IReadOnlyList<OutputDiagnostic>>(() =>
    {
        if (frame is not { Rows: > 0 }) return [];
        var hits = new List<LocationHit>();
        var history = frame.Alternate ? 0 : frame.History.Length;
        for (var page = 0; page < Pages; page++)
        {
            hits.AddRange(TerminalLocations.Visible(frame, links, above));
            if (above >= history) break;
            above = Math.Min(history, above + frame.Rows);
        }
        return Collect(frame, hits);
    });

    internal static IReadOnlyList<OutputDiagnostic> Collect(TerminalFrame frame, IReadOnlyList<LocationHit> hits)
    {
        var seen = new HashSet<OutputDiagnostic>();
        var diagnostics = new List<OutputDiagnostic>();
        var rows = new Dictionary<int, string?[]>();
        foreach (var hit in hits)
        {
            if (hit.Location is not { Line: not null } location) continue;
            var (start, end) = hit.Cells;
            var leading = string.Concat(Row(start.Row)[..start.Column].Select(cell => cell ?? " ")).TrimStart();
            // MSBuild prints absolute names containing spaces without quotes. A scanner of single
            // tokens may have found only the suffix. Never treat a network suffix as a relative name.
            if (!LocalLocation.Absolute(location.Path) && leading.Length > 0)
            {
                if (leading.Contains(@"\\") || leading.Contains("//")) continue;
                if (LocalLocation.Absolute(leading))
                {
                    if (hits.Any(item => item.Link is not null && item.Cells.Start.Row <= start.Row &&
                        item.Cells.End.Row >= start.Row && item.Cells.Start.CompareTo(start) < 0)) continue;
                    var path = leading + location.Path;
                    if (LocalLocation.Resolve(path) is null) continue;
                    location = location with { Path = path };
                }
                else if (leading.Contains(@":\") || leading.Contains(":/")) continue;
            }
            var tail = Row(end.Row);
            var message = Text(tail[(end.Column + 1)..]).TrimStart(' ', ':', '-');
            if (tail.LastOrDefault() is { } last && last != " " && end.Row + 1 < OutputRows.Count(frame))
                message = (message + Text(Row(end.Row + 1))).TrimStart(' ', ':', '-');
            if (!HasSeverity(message))
            {
                var prefix = leading.TrimEnd();
                // rustc separates the diagnostic from the source with a line beginning with an arrow.
                if (prefix == "-->" && start.Row > 0) prefix = Text(Row(start.Row - 1)).Trim();
                if (!HasSeverity(prefix)) continue;
                message = prefix;
            }
            var item = new OutputDiagnostic(location, message);
            if (seen.Add(item)) diagnostics.Add(item);
        }
        return diagnostics;

        string?[] Row(int row) => rows.TryGetValue(row, out var cells) ? cells :
            rows[row] = TerminalGrid.Line(frame, row);
        static string Text(string?[] cells) => string.Concat(cells.Select(cell => cell ?? " ")).TrimEnd();
    }

    private static bool HasSeverity(string message) =>
        Starts(message, "error") || Starts(message, "warning") || Starts(message, "fatal error") || Starts(message, "note");

    private static bool Starts(string message, string word) =>
        message.StartsWith(word, StringComparison.OrdinalIgnoreCase) &&
        (message.Length == word.Length || message[word.Length] is ' ' or ':' or '[');
}
