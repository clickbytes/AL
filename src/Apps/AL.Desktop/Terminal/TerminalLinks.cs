using System.Text;
using AL.Session.Contracts;

namespace AL.Desktop;

/// <param name="Address">Not checked. LinkPolicy decides whether it may be opened.</param>
/// <param name="Text">What the screen shows for the link, with what is written directly next to it.</param>
/// <param name="FromProgram">The program named the address itself, so the text may differ from it.</param>
internal sealed record LinkHit(string Address, string Text, CellSelection Cells, bool FromProgram);

/// <summary>
/// The link at a cell. Rows count as in a selection: the loaded history comes before the visible screen. A link of
/// the program wins over an address that is only written on the screen.
/// </summary>
internal static class TerminalLinks
{
    // An address that wraps is followed over this many rows in each direction.
    private const int WrapLimit = 40;
    private const string Stops = "<>\"`{}|\\^";

    internal static LinkHit? Find(TerminalFrame frame, TerminalLink[]? links, CellPoint point)
    {
        var history = frame.Alternate ? 0 : frame.History.Length;
        if (point.Row < 0 || point.Row >= history + frame.Rows || point.Column < 0 || point.Column >= frame.Columns)
            return null;
        return FromProgram(frame, links, history, point) ?? FromText(frame, history, point);
    }

    private static LinkHit? FromProgram(TerminalFrame frame, TerminalLink[]? links, int history, CellPoint point)
    {
        var row = point.Row - history;
        if (links?.FirstOrDefault(link => link.Row == row && point.Column >= link.Column &&
            point.Column < link.Column + link.Width) is not { } first)
            return null;
        var last = first;
        // A link that wraps arrives as one run for each row.
        while (first.Column == 0 && links.FirstOrDefault(link => link.Row == first.Row - 1 &&
            link.Column + link.Width == frame.Columns && link.Address == first.Address) is { } previous)
            first = previous;
        while (last.Column + last.Width == frame.Columns && links.FirstOrDefault(link => link.Row == last.Row + 1 &&
            link.Column == 0 && link.Address == last.Address) is { } next)
            last = next;

        // The text itself counts as well: next to other letters a name may not look like an address.
        var text = new StringBuilder();
        var around = new StringBuilder();
        for (var y = first.Row; y <= last.Row; y++)
        {
            var line = Line(frame, history, y + history);
            var from = y == first.Row ? first.Column : 0;
            var to = y == last.Row ? last.Column + last.Width : frame.Columns;
            for (var x = Math.Max(0, from); x < Math.Min(to, line.Length); x++) text.Append(line[x]);
            // A link on one part of an address looks like a link to the whole address.
            while (y == first.Row && from > 0 && Joined(line[from - 1])) from--;
            while (y == last.Row && to < line.Length && Joined(line[to])) to++;
            for (var x = Math.Max(0, from); x < Math.Min(to, line.Length); x++) around.Append(line[x]);
        }
        var shown = text.ToString().Trim();
        var whole = around.ToString().Trim();
        if (whole != shown) shown += " " + whole;
        // The address on the screen can also begin or end in another row.
        if (FromText(frame, history, point) is { } written && !shown.Contains(written.Text, StringComparison.Ordinal))
            shown += " " + written.Text;
        return new(first.Address, shown,
            new(new(first.Row + history, first.Column), new(last.Row + history, last.Column + last.Width - 1)), true);
    }

    // The empty second column of a wide character belongs to its text.
    private static bool Joined(string cell) => cell.Length == 0 || !char.IsWhiteSpace(cell[0]) && !Frames(cell[0]);

    // Box drawing and block characters frame the panes of full-screen programs.
    private static bool Frames(char value) => value is >= '\u2500' and <= '\u259F';

    private static LinkHit? FromText(TerminalFrame frame, int history, CellPoint point)
    {
        var rows = history + frame.Rows;
        int top = point.Row, bottom = point.Row;
        while (top > 0 && point.Row - top < WrapLimit && Full(Line(frame, history, top - 1))) top--;
        while (bottom < rows - 1 && bottom - point.Row < WrapLimit && Full(Line(frame, history, bottom))) bottom++;

        var text = new StringBuilder();
        List<CellPoint> cells = [];
        var target = -1;
        for (var row = top; row <= bottom; row++)
        {
            var line = Line(frame, history, row);
            for (var column = 0; column < line.Length; column++)
            {
                // The second column of a wide character belongs to the character before it.
                if (line[column].Length == 0)
                {
                    if (row == point.Row && column == point.Column) target = text.Length - 1;
                    continue;
                }
                if (row == point.Row && column == point.Column) target = text.Length;
                foreach (var character in line[column])
                {
                    text.Append(character);
                    cells.Add(new(row, column));
                }
            }
        }

        var joined = text.ToString();
        for (var from = 0; from < joined.Length;)
        {
            var start = joined.IndexOf("http", from, StringComparison.OrdinalIgnoreCase);
            if (start < 0) break;
            from = start + 4;
            var scheme = Scheme(joined.AsSpan(start));
            if (scheme == 0 || start > 0 && char.IsAsciiLetterOrDigit(joined[start - 1])) continue;
            var end = End(joined, start + scheme);
            from = end;
            if (end == start + scheme || target < start || target >= end) continue;
            var address = joined[start..end];
            return new(address, address, new(cells[start], cells[end - 1]), false);
        }
        return null;
    }

    private static int Scheme(ReadOnlySpan<char> text) =>
        text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ? 7 :
        text.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? 8 : 0;

    // Invisible and direction characters stay part of the address, so that the policy refuses it whole.
    private static int End(string text, int from)
    {
        var end = from;
        int round = 0, square = 0;
        for (; end < text.Length; end++)
        {
            var value = text[end];
            if (char.IsWhiteSpace(value) || Stops.Contains(value) || Frames(value)) break;
            if (value == '(') round++;
            else if (value == '[') square++;
            else if (value == ')' && --round < 0 || value == ']' && --square < 0) break;
        }
        while (end > from && text[end - 1] is '.' or ',' or ';' or ':' or '!' or '?' or '\'' or '(' or '[') end--;
        return end;
    }

    // A row that is written to its last column continues in the next one.
    private static bool Full(string[] line) =>
        line.Length > 0 && (line[^1].Length == 0 || !string.IsNullOrWhiteSpace(line[^1]));

    private static string[] Line(TerminalFrame frame, int history, int row)
    {
        var line = new string[frame.Columns];
        Array.Fill(line, " ");
        var runs = row < history
            ? [new TerminalRun(row, 0, frame.History[row], 0, 0)]
            : frame.Runs.Where(run => run.Row == row - history);
        foreach (var run in runs)
        {
            foreach (var cell in TerminalGrid.Cells(run.Text, run.Column, run.CellWidths))
            {
                if (cell.Column >= line.Length) break;
                line[cell.Column] = cell.Text;
                if (cell.Width == 2 && cell.Column + 1 < line.Length) line[cell.Column + 1] = "";
            }
        }
        return line;
    }
}
