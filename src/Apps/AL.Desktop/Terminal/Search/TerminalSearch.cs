using System.Text;
using AL.Session.Contracts;

namespace AL.Desktop;

internal static class TerminalSearch
{
    internal static IReadOnlyList<CellSelection> Find(TerminalFrame? frame, string query)
    {
        var matches = new List<CellSelection>();
        if (frame is null || query.Length == 0)
            return matches;

        var line = new SearchLine();
        var history = frame.Alternate ? [] : frame.History;
        for (var row = 0; row < history.Length; row++)
        {
            line.Append(history[row], 0, null, frame.Columns);
            line.Find(row, query, matches);
        }

        foreach (var row in frame.Runs.OrderBy(run => run.Column).GroupBy(run => run.Row).OrderBy(row => row.Key))
        {
            foreach (var run in row)
                line.Append(run.Text, run.Column, run.CellWidths, frame.Columns);
            line.Find(history.Length + row.Key, query, matches);
        }
        return matches;
    }

    private sealed class SearchLine
    {
        private readonly StringBuilder text = new();
        private readonly List<(int Start, int End)> columns = [];
        private int nextColumn;

        internal void Append(string value, int column, int[]? widths, int limit)
        {
            foreach (var cell in TerminalGrid.Cells(value, column, widths))
            {
                if (cell.Column >= limit)
                    break;
                if (cell.Column < nextColumn)
                    continue;
                while (nextColumn < cell.Column)
                {
                    text.Append(' ');
                    columns.Add((nextColumn, nextColumn));
                    nextColumn++;
                }
                text.Append(cell.Text);
                nextColumn = Math.Min(cell.Column + cell.Width, limit);
                for (var i = 0; i < cell.Text.Length; i++)
                    columns.Add((cell.Column, nextColumn - 1));
            }
        }

        internal void Find(int row, string query, List<CellSelection> matches)
        {
            if (text.Length >= query.Length)
            {
                var content = text.ToString();
                var index = 0;
                while ((index = content.IndexOf(query, index, StringComparison.OrdinalIgnoreCase)) >= 0)
                {
                    matches.Add(new(new(row, columns[index].Start),
                        new(row, columns[index + query.Length - 1].End)));
                    index += query.Length;
                }
            }
            text.Clear();
            columns.Clear();
            nextColumn = 0;
        }
    }
}
