using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>A bounded read of immutable frames. All row numbers include the loaded history.</summary>
internal static class OutputRows
{
    internal const int Limit = 500;

    internal static int Count(TerminalFrame frame) => (frame.Alternate ? 0 : frame.History.Length) + frame.Rows;

    internal static string[] Read(TerminalFrame frame, int first, int end)
    {
        if (first < 0 || first > end || end > Count(frame) || end - first > Limit)
            throw new ArgumentOutOfRangeException(nameof(first));
        var history = frame.Alternate ? 0 : frame.History.Length;
        var rows = new string[end - first];
        var runs = frame.Runs.Where(run => run.Row >= first - history && run.Row < end - history)
            .ToLookup(run => run.Row);
        for (var y = first; y < end; y++)
        {
            if (y < history) rows[y - first] = frame.History[y].TrimEnd(' ');
            else
            {
                var one = frame with { Runs = [.. runs[y - history]] };
                var cells = TerminalGrid.Line(one, y);
                rows[y - first] = string.Concat(cells.Select(cell => cell ?? " ")).TrimEnd(' ');
            }
        }
        return rows;
    }

    internal static string[] Recent(TerminalFrame frame)
    {
        var end = Count(frame);
        var rows = Read(frame, Math.Max(0, end - Limit), end);
        return rows[..(Array.FindLastIndex(rows, row => row.Length > 0) + 1)];
    }

    // The live frame only includes a tail of history. Fetch missing rows at the frozen offset
    // without replacing the pane's frame, moving its scroll position, or joining different snapshots.
    internal static async Task<(string[] Previous, string[] Latest)?> ReadCommandsAsync(
        TerminalFrame frame, TerminalPrompts? marks, Func<long, int, Task<TerminalHistoryPage?>> read, Func<bool> current)
    {
        if (frame.Alternate || marks is not { Alternate: false, Rows.Length: >= 3 } ||
            frame.Offset != marks.Offset || marks.Rows[^3] < 0 ||
            marks.Rows[^1] - marks.Rows[^3] > 2 * (Limit + 1)) return null;
        var pages = new Stack<string[]>();
        var loaded = frame.History.Length;
        while (marks.History - loaded > marks.Rows[^3])
        {
            if (pages.Count == 12 || !current()) return null;
            var page = await read(frame.Offset, loaded);
            if (page is not { Evicted: false, Rows.Length: > 0 } || page.Offset != frame.Offset ||
                page.Total != marks.History || page.First + page.Rows.Length != marks.History - loaded) return null;
            pages.Push(page.Rows);
            loaded += page.Rows.Length;
        }
        if (!current()) return null;
        if (pages.Count > 0) frame = frame with { History = [.. pages.SelectMany(rows => rows), .. frame.History] };
        return await Task.Run(() => Commands(frame, marks));
    }

    /// <summary>Two closed ranges need three prompt marks at the very same output offset.</summary>
    internal static (string[] Previous, string[] Latest)? Commands(TerminalFrame frame, TerminalPrompts? marks)
    {
        if (frame.Alternate || marks is not { Alternate: false, Rows.Length: >= 3 } || frame.Offset != marks.Offset ||
            marks.History < frame.History.Length) return null;
        var missing = marks.History - frame.History.Length;
        var a = marks.Rows[^3] - missing;
        var b = marks.Rows[^2] - missing;
        var c = marks.Rows[^1] - missing;
        if (a < 0 || a >= b || b >= c || c >= Count(frame) || b - a - 1 > Limit || c - b - 1 > Limit)
            return null;
        return (Read(frame, a + 1, b), Read(frame, b + 1, c));
    }
}
