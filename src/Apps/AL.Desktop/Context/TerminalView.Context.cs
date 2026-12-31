using Avalonia;

namespace AL.Desktop;

internal sealed partial class TerminalView
{
    internal Func<Task>? ContextActions { get; set; }
    private Point? contextPoint;

    internal string? SelectedContext()
    {
        if (frame is null || selection is not { } range) return null;
        // Keep palette and menu construction bounded even on Select All in a long scrollback.
        if ((long)(range.Last.Row - range.First.Row + 1) * frame.Columns > 512 * 1024) return null;
        return TerminalGrid.Copy(frame, range);
    }

    internal string ContextText(LocationHit? hit, bool fromMenu)
    {
        var point = fromMenu ? contextPoint : linkPointer;
        if (fromMenu) contextPoint = null;
        if (HasSelection) return SelectedContext() ?? "";
        if (hit?.Link is { } link) return Decide(link)?.Target ?? "";
        if (hit?.Location is { } location) return location.Path;
        if (frame is not { Rows: > 0, Columns: > 0 }) return "";
        var cell = point is { } p ? Cell(p) : new CellPoint(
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

    internal LocationHit? HoveredLocation() => linkPointer is { } point ? LocationAt(point) : null;
}
