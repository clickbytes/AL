using AL.Session.Contracts;
using Avalonia;

namespace AL.Desktop;

/// <summary>
/// The text that a command takes from a terminal: the selection, else the link or path that was hit, else the word
/// there.
/// </summary>
internal sealed class TerminalContextText(TerminalSurface surface, TerminalSelection selection,
    TerminalScrollback scrollback, TerminalLinkHover links)
{
    /// <param name="fromMenu">The command comes from the menu of a right click, which names its own place.</param>
    internal string For(LocationHit? hit, bool fromMenu)
    {
        var point = links.ContextPoint(fromMenu);
        if (surface.Frame is not null && selection.Exists) return selection.Context() ?? "";
        if (hit?.Link is { } link) return TerminalLinkHover.Decide(link)?.Target ?? "";
        if (hit?.Location is { } location) return location.Path;
        if (surface.Frame is not { Rows: > 0, Columns: > 0 } frame) return "";
        return Word(frame, point is { } at ? surface.Cell(at, scrollback.Offset) : null);
    }

    // Without a click or a pointer the cell is the cursor. A line about a port that is in use stays whole.
    private static string Word(TerminalFrame frame, CellPoint? clicked)
    {
        var cell = clicked ?? new CellPoint(
            (frame.Alternate ? 0 : frame.History.Length) + Math.Clamp(frame.CursorRow, 0, frame.Rows - 1),
            Math.Clamp(frame.CursorColumn, 0, frame.Columns - 1));
        var row = TerminalGrid.Line(frame, cell.Row);
        var column = Math.Clamp(cell.Column, 0, row.Length - 1);
        var start = column;
        var end = column;
        while (start > 0 && !string.IsNullOrWhiteSpace(row[start - 1])) start--;
        while (end < row.Length && !string.IsNullOrWhiteSpace(row[end])) end++;
        var token = string.Concat(row[start..end]).Trim(' ', '\'', '"', '`', ',', ';');
        var line = string.Concat(row.Select(item => item ?? " ")).Trim();
        return line.Contains("EADDRINUSE", StringComparison.OrdinalIgnoreCase) ? line : token;
    }
}
