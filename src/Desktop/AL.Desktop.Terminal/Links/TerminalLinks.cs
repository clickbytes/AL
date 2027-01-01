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
    private const string Stops = "<>\"`{}|\\^";

    internal static LinkHit? Find(TerminalFrame frame, TerminalLink[]? links, CellPoint point) =>
        TerminalLocations.Find(frame, links, point)?.Link;

    // OSC 8 runs are relative to the live screen, even when the view also contains scrollback.
    internal static IEnumerable<LinkHit> FromProgram(TerminalLink[]? links, int history, int columns,
        int top, int bottom, Func<int, string?[]> row)
    {
        if (links is not { Length: > 0 } || bottom < history) yield break;
        var ordered = links.OrderBy(link => link.Row).ThenBy(link => link.Column).ToArray();
        for (var index = 0; index < ordered.Length; index++)
        {
            var first = ordered[index];
            if (first.Row < 0 || first.Column < 0 || first.Width <= 0 || first.Width > columns - first.Column) continue;
            var last = first;
            while (last.Column + last.Width == columns && index + 1 < ordered.Length &&
                ordered[index + 1] is { Column: 0 } next && next.Row == last.Row + 1 && next.Address == first.Address &&
                next.Width > 0 && next.Width <= columns)
            {
                last = next;
                index++;
            }
            if (first.Row + history > bottom || last.Row + history < top) continue;
            var cells = new CellSelection(new(first.Row + history, first.Column),
                new(last.Row + history, last.Column + last.Width - 1));
            yield return new(first.Address, Label(cells, row), cells, true);
        }
    }

    private static string Label(CellSelection cells, Func<int, string?[]> row)
    {
        // Include adjacent text so a disguised host still triggers confirmation.
        var text = new StringBuilder();
        var around = new StringBuilder();
        for (int y = cells.Start.Row; y <= cells.End.Row; y++)
        {
            var line = row(y);
            int from = y == cells.Start.Row ? cells.Start.Column : 0;
            int to = y == cells.End.Row ? cells.End.Column + 1 : line.Length;
            for (int x = from; x < to; x++) text.Append(line[x] ?? " ");
            while (y == cells.Start.Row && from > 0 && Joined(line[from - 1])) from--;
            while (y == cells.End.Row && to < line.Length && Joined(line[to])) to++;
            for (int x = from; x < to; x++) around.Append(line[x] ?? " ");
        }
        var shown = text.ToString().Trim();
        var whole = around.ToString().Trim();
        return whole == shown ? shown : shown + " " + whole;
    }

    // The empty second column of a wide character belongs to its text.
    private static bool Joined(string? cell) =>
        cell is not null && (cell.Length == 0 || !char.IsWhiteSpace(cell[0]) && !Frames(cell[0]));

    // Box drawing and block characters frame the panes of full-screen programs.
    private static bool Frames(char value) => value is >= '\u2500' and <= '\u259F';

    internal static IEnumerable<LinkHit> FromText(string joined, Func<int, int, CellSelection> cells)
    {
        for (var from = 0; from < joined.Length;)
        {
            var start = joined.IndexOf("http", from, StringComparison.OrdinalIgnoreCase);
            if (start < 0) yield break;
            from = start + 4;
            var scheme = Scheme(joined.AsSpan(start));
            if (scheme == 0 || start > 0 && char.IsAsciiLetterOrDigit(joined[start - 1])) continue;
            var end = End(joined, start + scheme);
            from = end;
            if (end == start + scheme) continue;
            var address = joined[start..end];
            yield return new(address, address, cells(start, end - start), false);
        }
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
}
