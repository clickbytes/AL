using System.Globalization;
using System.Text;
using AL.Session.Contracts;

namespace AL.Desktop;

internal readonly record struct CellPoint(int Row, int Column) : IComparable<CellPoint>
{
    public int CompareTo(CellPoint other) =>
        Row == other.Row ? Column.CompareTo(other.Column) : Row.CompareTo(other.Row);
}

internal readonly record struct CellSelection(CellPoint Start, CellPoint End)
{
    public CellPoint First => Start.CompareTo(End) <= 0 ? Start : End;
    public CellPoint Last => Start.CompareTo(End) >= 0 ? Start : End;
    public bool Contains(CellPoint point) => First.CompareTo(point) <= 0 && Last.CompareTo(point) >= 0;
}

internal readonly record struct TerminalMetrics(int FontSize, double CellWidthDip = TerminalGrid.CellWidth,
    double CellHeightDip = TerminalGrid.CellHeight, double BaselineDip = 14)
{
    internal const int DefaultFontSize = AL.Commands.CapabilityRegistry.DefaultFontSize;
    internal static TerminalMetrics Default => new(DefaultFontSize);
    private double Scale => FontSize / (double)DefaultFontSize;
    internal double CellWidth => CellWidthDip * Scale;
    internal double CellHeight => CellHeightDip * Scale;
    internal float Baseline => (float)(BaselineDip * Scale);
    internal float Underline => (float)(Math.Min(CellHeightDip - 1, BaselineDip + 2) * Scale);
    internal float X(int column) => (float)(TerminalGrid.Inset + column * CellWidth);
    internal float Y(int row) => (float)(TerminalGrid.Inset + row * CellHeight);
}

internal static class TerminalGrid
{
    public const double Inset = 8;
    public const double CellWidth = 9;
    public const double CellHeight = 19;

    public static IEnumerable<(int Column, int Width, string Text)> Cells(string text, int column = 0, int[]? widths = null)
    {
        var elements = StringInfo.GetTextElementEnumerator(text);
        var index = 0;
        while (elements.MoveNext())
        {
            var value = elements.GetTextElement();
            var first = Rune.GetRuneAt(value, 0).Value;
            var width = first is >= 0x1100 and <= 0x115F or >= 0x2E80 and <= 0xA4CF
                or >= 0xAC00 and <= 0xD7A3 or >= 0xF900 and <= 0xFAFF
                or >= 0xFE10 and <= 0xFE6F or >= 0xFF00 and <= 0xFF60 or >= 0xFFE0 and <= 0xFFE6
                or >= 0x1F300 and <= 0x1FAFF or >= 0x20000 and <= 0x3FFFD ? 2 : 1;
            if (widths is not null && index < widths.Length)
                width = Math.Clamp(widths[index], 1, 2);
            index++;
            yield return (column, width, value);
            column += width;
        }
    }

    /// <summary>
    /// The text in each column of a row, counted from the first history row. An empty column is null, and the second
    /// column of a wide character is empty.
    /// </summary>
    internal static string?[] Line(TerminalFrame frame, int row)
    {
        var history = frame.Alternate ? [] : frame.History;
        var line = new string?[frame.Columns];
        var runs = row < history.Length
            ? new[] { new TerminalRun(row, 0, history[row], 0, 0) }
            : frame.Runs.Where(run => run.Row == row - history.Length);
        foreach (var run in runs)
        {
            foreach (var cell in Cells(run.Text, run.Column, run.CellWidths))
            {
                if (cell.Column >= line.Length)
                    break;
                line[cell.Column] = cell.Text;
                if (cell.Width == 2 && cell.Column + 1 < line.Length)
                    line[cell.Column + 1] = string.Empty;
            }
        }
        return line;
    }

    public static string Copy(TerminalFrame frame, CellSelection selection)
    {
        var result = new StringBuilder();
        for (var row = selection.First.Row; row <= selection.Last.Row; row++)
        {
            if (row > selection.First.Row)
                result.AppendLine();
            var line = Line(frame, row);
            var from = row == selection.First.Row ? selection.First.Column : 0;
            var to = row == selection.Last.Row ? selection.Last.Column : frame.Columns - 1;
            var text = string.Concat(line[from..(to + 1)].Select(cell => cell ?? " "));
            result.Append(text.TrimEnd(' '));
        }
        return result.ToString();
    }
}
