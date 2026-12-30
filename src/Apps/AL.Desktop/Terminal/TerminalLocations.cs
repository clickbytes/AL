using System.Text;
using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>Maps the text of the requested rows to terminal cells without inspecting the file system.</summary>
internal static class TerminalLocations
{
    // Match the link detector's limit on wrapped rows above and below the requested region.
    private const int WrapLimit = 40;

    internal static LocationHit? Find(TerminalFrame frame, TerminalLink[]? links, CellPoint point)
    {
        if (point.Column < 0 || point.Column >= frame.Columns) return null;
        return OnRow(frame, links, point.Row).FirstOrDefault(hit => hit.Cells.Contains(point));
    }

    internal static IReadOnlyList<LocationHit> OnRow(TerminalFrame frame, TerminalLink[]? links, int row)
    {
        int history = frame.Alternate ? 0 : frame.History.Length;
        return row < 0 || row >= history + frame.Rows || frame.Columns <= 0
            ? [] : Scan(frame, links, history, row, row);
    }

    internal static IReadOnlyList<LocationHit> Visible(TerminalFrame frame, TerminalLink[]? links, int historyOffset)
    {
        if (frame.Rows <= 0 || frame.Columns <= 0) return [];
        int history = frame.Alternate ? 0 : frame.History.Length;
        int top = history - Math.Clamp(historyOffset, 0, history);
        return Scan(frame, links, history, top, top + frame.Rows - 1);
    }

    private static List<LocationHit> Scan(TerminalFrame frame, TerminalLink[]? links, int history, int top, int bottom)
    {
        // Avoid indexing unrelated screen runs for a pointer hit or a page of history.
        Dictionary<int, TerminalRun[]>? runs = null;
        int liveRows = 0;
        var rows = new Dictionary<int, string?[]>();
        string?[] Row(int y)
        {
            if (rows.TryGetValue(y, out var line)) return line;
            if (y >= history && ++liveRows == 3)
                runs = frame.Runs.GroupBy(run => run.Row).ToDictionary(g => g.Key, g => g.ToArray());
            var source = runs is null || y < history ? frame : frame with { Runs = runs.GetValueOrDefault(y - history) ?? [] };
            return rows[y] = TerminalGrid.Line(source, y);
        }

        // Include enough context to reconstruct a wrapped target even if just its middle is visible.
        int first = top, last = bottom;
        while (first > 0 && top - first < WrapLimit && Full(Row(first - 1))) first--;
        while (last + 1 < history + frame.Rows && last - bottom < WrapLimit && Full(Row(last))) last++;
        var named = TerminalLinks.FromProgram(links, history, frame.Columns, first, last, Row).ToArray();
        List<LocationHit> hits = [];
        int programAtUrl = 0, programAtPath = 0;
        for (int start = first; start <= last;)
        {
            int end = start;
            while (end < last && end - start < 2 * WrapLimit && Full(Row(end))) end++;
            var line = new LogicalLine(start, end, Row);
            var urls = TerminalLinks.FromText(line.Text, line.Range).ToArray();
            foreach (var url in urls)
            {
                if (!Covered(named, ref programAtUrl, url.Cells))
                {
                    if (Complete(url.Cells)) Add(new(url.Cells, url, null));
                    continue;
                }
                for (int i = programAtUrl; i < named.Length && named[i].Cells.Start.CompareTo(url.Cells.End) <= 0; i++)
                {
                    var link = named[i];
                    // A program may link just one part of a URL that wraps across rows.
                    if (!link.Text.Contains(url.Text, StringComparison.Ordinal))
                        named[i] = link with { Text = link.Text + " " + url.Text };
                }
            }
            int urlAtPath = 0;
            foreach (var match in TerminalLocationText.Find(line.Text))
            {
                var cells = line.Range(match.Start, match.Length);
                // Reject the whole candidate, including the uncovered pieces of a partially linked path.
                if (!Complete(cells) || Covered(named, ref programAtPath, cells) || Covered(urls, ref urlAtPath, cells)) continue;
                if (match.Location.Path.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                {
                    var link = new LinkHit(match.Location.Path, line.Text.Substring(match.Start, match.Length), cells, false);
                    Add(new(cells, link, null));
                }
                else Add(new(cells, null, match.Location));
            }

            // Fail closed rather than offer a clipped target at the wrap budget.
            bool Complete(CellSelection cells)
            {
                if (cells.Start == new CellPoint(start, 0) && start > 0 && Full(Row(start - 1))) return false;
                if (cells.End.Row != end || end + 1 >= history + frame.Rows || !Full(Row(end))) return true;
                // Punctuation stripped from the candidate could be the middle of a longer URL or diagnostic.
                var tail = Row(end);
                for (int x = cells.End.Column + 1; x < tail.Length; x++)
                    if (tail[x] is null || tail[x] is { Length: > 0 } cell && char.IsWhiteSpace(cell[0])) return true;
                return false;
            }
            start = end + 1;
        }
        foreach (var link in named) Add(new(link.Cells, link, null));
        hits.Sort((a, b) => a.Cells.Start.CompareTo(b.Cells.Start));
        return hits;

        void Add(LocationHit hit)
        {
            if (hit.Cells.End.Row >= top && hit.Cells.Start.Row <= bottom) hits.Add(hit);
        }
    }

    private static bool Full(string?[] row) =>
        row[^1] is { } last && (last.Length == 0 || !string.IsNullOrWhiteSpace(last));

    // Both recognizers return non-overlapping spans in text order. Each pass visits each link at most once.
    private static bool Covered(LinkHit[] links, ref int index, CellSelection cells)
    {
        while (index < links.Length && links[index].Cells.End.CompareTo(cells.Start) < 0) index++;
        return index < links.Length && links[index].Cells.Start.CompareTo(cells.End) <= 0;
    }

    private sealed class LogicalLine
    {
        private readonly List<CellPoint> cells = [];
        private readonly Func<int, string?[]> row;
        internal string Text { get; }

        internal LogicalLine(int first, int last, Func<int, string?[]> row)
        {
            this.row = row;
            var text = new StringBuilder();
            for (int y = first; y <= last; y++)
            {
                var line = row(y);
                for (int x = 0; x < line.Length; x++)
                {
                    // One grapheme can occupy multiple UTF-16 code units and two terminal columns.
                    var value = line[x] ?? " ";
                    text.Append(value);
                    for (int i = 0; i < value.Length; i++) cells.Add(new(y, x));
                }
            }
            Text = text.ToString();
        }

        internal CellSelection Range(int start, int length)
        {
            var end = cells[start + length - 1];
            var line = row(end.Row);
            if (end.Column + 1 < line.Length && line[end.Column + 1] == "") end = new(end.Row, end.Column + 1);
            return new(cells[start], end);
        }
    }
}
