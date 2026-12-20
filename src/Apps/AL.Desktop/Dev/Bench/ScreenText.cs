using System.Text;
using AL.Session.Contracts;

namespace AL.Desktop;

// Reads what a terminal frame shows. Rows are joined without a separator so a marker wrapped over two rows still matches.
internal static class ScreenText
{
    internal static string Joined(TerminalFrame frame)
    {
        var text = new StringBuilder();
        var row = new StringBuilder();
        var current = -1;
        foreach (var run in frame.Runs.OrderBy(run => run.Row).ThenBy(run => run.Column))
        {
            if (run.Row != current)
            {
                Finish(text, row);
                current = run.Row;
            }
            row.Append(run.Text);
        }
        Finish(text, row);
        return text.ToString();
    }

    private static void Finish(StringBuilder text, StringBuilder row)
    {
        if (row.Length == 0) return;
        text.Append(row.ToString().TrimEnd());
        row.Clear();
    }

    // Cheap on the hot path: the joined text is built only when a run holds the start of the marker.
    internal static bool Contains(TerminalFrame frame, string marker)
    {
        var head = marker.Length > 6 ? marker[..6] : marker;
        var possible = false;
        foreach (var run in frame.Runs)
        {
            if (run.Text.Contains(marker, StringComparison.Ordinal)) return true;
            possible |= run.Text.Contains(head, StringComparison.Ordinal);
        }
        return possible && Joined(frame).Contains(marker, StringComparison.Ordinal);
    }

    // Cell index of the cursor, counted row by row. It grows by one for every echoed single-width character.
    internal static int CursorIndex(TerminalFrame frame) => frame.CursorRow * frame.Columns + frame.CursorColumn;
}
