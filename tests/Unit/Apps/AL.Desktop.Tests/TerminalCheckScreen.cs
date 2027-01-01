using System.Globalization;
using AL.Desktop;
using AL.Session.Contracts;
using Avalonia;

/// <summary>A screen of 20 by 4 cells for the checks of the terminal view that need no window.</summary>
internal static class TerminalCheckScreen
{
    internal const int Columns = 20;
    internal const int Rows = 4;

    internal static TerminalFrame Frame(long offset, string[] history, bool alternate = false, params string[] rows) =>
        new(offset, Columns, Rows, 0, 0, true, alternate, false,
            [.. rows.Select((text, row) => new TerminalRun(row, 0, text, 0xEEEEEE, 0))], history);

    internal static string[] History(int rows, string text = "old") =>
        [.. Enumerable.Range(0, rows).Select(row => text + " " + row.ToString(CultureInfo.InvariantCulture))];

    /// <summary>The middle of a cell of the screen, as the default metrics lay it out.</summary>
    internal static Point At(int column, int row) => new(TerminalGrid.Inset + TerminalGrid.CellWidth * (column + .5),
        TerminalGrid.Inset + TerminalGrid.CellHeight * (row + .5));

    internal static TerminalScrollback Scrollback(TerminalSurface surface, TerminalSelection selection,
        PaneFeedback feedback, Action<FrameChange>? replaced = null) =>
        new(surface, selection, feedback, new ScrollbackHooks
        {
            Replaced = replaced ?? (_ => { }),
            RefreshLink = () => { },
            SearchFrameChanged = _ => { },
            Redraw = () => { }
        });

    internal static void Same<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"Expected {expected}, received {actual}.");
    }
}
