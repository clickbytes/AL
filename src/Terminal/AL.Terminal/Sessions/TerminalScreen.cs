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
    private string[]? historyRows;
    private readonly HistoryBuffer pages = new();
    private readonly Queue<TerminalChange> changes = new();
    private long earliest;
    private int retainedBytes;

    internal long Offset { get; private set; }

    internal TerminalScreen(int columns, int rows, int historyCapacity = TerminalHistoryPage.Capacity)
    {
        terminal = new(columns, rows, historyCapacity);
        main = terminal.Buffer;
    }

    internal void Feed(ReadOnlySpan<byte> bytes)
    {
        terminal.Feed(bytes);
        if (terminal.AlternateBufferActive || main.HistoryCount < pages.Count) pages.Clear();
        Offset += bytes.Length;
        Retain(new(Offset, bytes.ToArray()));
    }

    internal void Resize(int width, int height)
    {
        terminal.Resize(width, height);
        pages.Clear();
        Offset++;
        Retain(new(Offset, [], width, height));
    }

    private void Retain(TerminalChange change)
    {
        historyRows = null;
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
            RunColors colors = default;
            for (int x = 0; x < terminal.Columns; x++)
            {
                var cell = row[x];
                if (cell.IsWideContinuation)
                    continue;
                var next = Colors(cell.Attributes);
                var value = CellText(cell);
                if (text.Length != 0 && (colors != next || cell.DisplayWidth > 1))
                {
                    runs.Add(colors.Run(y, start, text.ToString()));
                    text.Clear();
                }
                if (cell.DisplayWidth > 1)
                {
                    runs.Add(next.Run(y, x, value, [cell.DisplayWidth]));
                    continue;
                }
                if (text.Length == 0)
                    start = x;
                colors = next;
                text.Append(value);
            }
            if (text.Length != 0)
                runs.Add(colors.Run(y, start, text.ToString()));
        }

        // Multiple readers can request the same state with different continuation offsets.
        // Keep the immutable strings, but never expose the cached array to a reader.
        historyRows ??= ReadHistory(Math.Min(main.HistoryCount, HistoryLimit));
        string[] history = historyRows.Length == 0 ? [] : (string[])historyRows.Clone();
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

    private readonly record struct RunColor(int Rgb, TerminalDefaultColor Default);

    private readonly record struct RunColors(RunColor Foreground, RunColor Background, int Style)
    {
        internal TerminalRun Run(int row, int column, string text, int[]? cellWidths = null) =>
            new(row, column, text, Foreground.Rgb, Background.Rgb,
                TerminalRun.EncodeColorRoles(Style, Foreground.Default, Background.Default), cellWidths);
    }

    private RunColor ResolveColor(TermColor color, bool foreground)
    {
        var rgb = (int)(color.ToArgb(terminal.Scheme, foreground) & 0xFFFFFF);
        var role = foreground ? TerminalDefaultColor.Foreground : TerminalDefaultColor.Background;
        return new(rgb, color.Kind == ColorKind.Default ? role : TerminalDefaultColor.None);
    }

    private RunColors Colors(CellAttributes attributes)
    {
        var flags = attributes.Flags;
        var fg = ResolveColor(attributes.Foreground, true);
        var bg = ResolveColor(attributes.Background, false);
        if (flags.HasFlag(CellFlags.Inverse) != terminal.ReverseVideo)
            (fg, bg) = (bg, fg);
        int style = (flags.HasFlag(CellFlags.Bold) ? 1 : 0) |
            (flags.HasFlag(CellFlags.Italic) ? 2 : 0) |
            (flags.HasFlag(CellFlags.Underline) ? 4 : 0);
        return new(fg, bg, style);
    }

    private static string CellText(Cell cell)
    {
        if (cell.Attributes.Flags.HasFlag(CellFlags.Invisible)) return " ";
        var text = cell.Text;
        return string.IsNullOrEmpty(text) ? " " : text;
    }

    internal TerminalHistoryPage ReadPage(long offset, int before, int count) =>
        pages.Read(offset, before, count, Offset, terminal.AlternateBufferActive, main.HistoryCount, ReadHistory);

    private string[] ReadHistory(int count)
    {
        if (count == 0) return [];

        // Snapshot runs under TerminalSession.screenGate. Read only the historical
        // rows instead of cloning both the viewport and history via CreateSnapshot.
        var rows = new string[count];
        var text = new StringBuilder(terminal.Columns);
        var original = main.ScrollOffset;
        try
        {
            for (int i = 0; i < count; i++)
            {
                main.ScrollOffset = count - i;
                text.Clear();
                for (int x = 0; x < main.Columns; x++)
                {
                    var cell = main.GetCell(x, 0);
                    if (!cell.IsWideContinuation)
                        text.Append(CellText(cell));
                }
                while (text.Length > 0 && char.IsWhiteSpace(text[^1]))
                    text.Length--;
                rows[i] = text.ToString();
            }
        }
        finally
        {
            main.ScrollOffset = original;
        }
        return rows;
    }

    public void Dispose() => terminal.Dispose();
}
