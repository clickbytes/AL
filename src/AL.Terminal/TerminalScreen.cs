using System.Text;
using AL.Session.Contracts;
using Devolutions.Terminal.Core;

namespace AL.Terminal;

internal sealed class TerminalScreen : IDisposable
{
    internal const int HistoryLimit = 100;
    internal const int ChangeWindow = 65536;
    internal const int ChangeLimit = 1024;
    private readonly TerminalEngine terminal;
    private readonly TextBuffer main;
    private readonly Queue<TerminalChange> changes = new();
    private long earliest;
    private int retainedBytes;

    internal long Offset { get; private set; }

    internal TerminalScreen(int columns, int rows)
    {
        terminal = new(columns, rows, HistoryLimit);
        main = terminal.Buffer;
    }

    internal void Feed(ReadOnlySpan<byte> bytes)
    {
        terminal.Feed(bytes);
        Offset += bytes.Length;
        Retain(new(Offset, bytes.ToArray()));
    }

    internal void Resize(int width, int height)
    {
        terminal.Resize(width, height);
        Offset++;
        Retain(new(Offset, [], width, height));
    }

    private void Retain(TerminalChange change)
    {
        changes.Enqueue(change);
        retainedBytes += change.Bytes.Length;
        while (retainedBytes > ChangeWindow || changes.Count > ChangeLimit)
        {
            var dropped = changes.Dequeue();
            earliest = dropped.Offset;
            retainedBytes -= dropped.Bytes.Length;
        }
    }

    internal TerminalFrame Snapshot(long after)
    {
        List<TerminalRun> runs = [];
        for (int y = 0; y < terminal.Rows; y++)
        {
            var row = terminal.Buffer.GetRow(y);
            var text = new StringBuilder(terminal.Columns);
            int start = 0;
            (int Foreground, int Background, int Style) colors = default;
            for (int x = 0; x < terminal.Columns; x++)
            {
                var cell = row[x];
                if (cell.IsWideContinuation)
                    continue;
                var next = Colors(cell.Attributes);
                var value = CellText(cell);
                if (text.Length != 0 && (colors != next || cell.DisplayWidth > 1))
                {
                    runs.Add(new(y, start, text.ToString(), colors.Foreground, colors.Background, colors.Style));
                    text.Clear();
                }
                if (cell.DisplayWidth > 1)
                {
                    runs.Add(new(y, x, value, next.Foreground, next.Background, next.Style, [cell.DisplayWidth]));
                    continue;
                }
                if (text.Length == 0)
                    start = x;
                colors = next;
                text.Append(value);
            }
            if (text.Length != 0)
                runs.Add(new(y, start, text.ToString(), colors.Foreground, colors.Background, colors.Style));
        }

        string[] history = main.CreateSnapshot(true).Lines
            .Take(main.HistoryCount)
            .Select(line => RowText(line.Cells))
            .ToArray();
        bool gap = after >= 0 && after != Offset && after != earliest &&
            !changes.Any(change => change.Offset == after);
        TerminalChange[] continuation = after < 0 || gap
            ? []
            : changes.Where(change => change.Offset > after)
                .Select(change => change with { Bytes = (byte[])change.Bytes.Clone() }).ToArray();
        return new(Offset, terminal.Columns, terminal.Rows, terminal.CursorX, terminal.CursorY,
            terminal.CursorVisible, terminal.AlternateBufferActive,
            gap, runs.ToArray(), history, terminal.ApplicationCursorKeys, terminal.BracketedPaste,
            continuation);
    }

    private int Rgb(TermColor color, bool foreground) =>
        (int)(color.ToArgb(terminal.Scheme, foreground) & 0xFFFFFF);

    private (int Foreground, int Background, int Style) Colors(CellAttributes attributes)
    {
        var flags = attributes.Flags;
        int fg = Rgb(attributes.Foreground, true);
        int bg = Rgb(attributes.Background, false);
        if (flags.HasFlag(CellFlags.Inverse) != terminal.ReverseVideo)
            (fg, bg) = (bg, fg);
        int style = (flags.HasFlag(CellFlags.Bold) ? 1 : 0) |
            (flags.HasFlag(CellFlags.Italic) ? 2 : 0) |
            (flags.HasFlag(CellFlags.Underline) ? 4 : 0);
        return (fg, bg, style);
    }

    private static string CellText(Cell cell) =>
        string.IsNullOrEmpty(cell.Text) || cell.Attributes.Flags.HasFlag(CellFlags.Invisible) ? " " : cell.Text;

    private static string RowText(IEnumerable<Cell> row)
    {
        var text = new StringBuilder();
        foreach (var cell in row)
            if (!cell.IsWideContinuation)
                text.Append(CellText(cell));
        return text.ToString().TrimEnd();
    }

    public void Dispose() => terminal.Dispose();
}
