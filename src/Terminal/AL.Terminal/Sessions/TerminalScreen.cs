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
    private readonly ProgramStateTracker program = new();
    private readonly SynchronizedFrame synchronized;
    private readonly ScreenLinks links;
    private readonly ScreenPrompts prompts;
    private readonly SubmittedLines lines = new();
    private TerminalLink[]? heldLinks;
    private readonly SequenceBoundary boundary = new();
    private readonly List<byte[]> answers = [];
    private bool invalidated;
    private long earliest;
    private int retainedBytes;

    internal long Offset { get; private set; }
    /// <summary>Counted as the output arrives, also while a frame is held.</summary>
    internal long Bells { get; private set; }
    /// <summary>The offset of the frame that readers get now.</summary>
    internal long VisibleOffset => synchronized.Current?.Offset ?? Offset;
    internal TerminalFrame? Held => synchronized.Current;
    internal TimeSpan? HeldFor => synchronized.Remaining;
    internal ProgramReport? Program => program.Current;
    internal string? Title => terminal.Title is { Length: > 0 and <= 256 } title ? title : null;

    internal TerminalScreen(int columns, int rows, int historyCapacity = TerminalHistoryPage.Capacity,
        TimeSpan? updateLimit = null)
    {
        terminal = new(columns, rows, historyCapacity);
        main = terminal.Buffer;
        synchronized = new(updateLimit ?? TimeSpan.FromMilliseconds(150));
        links = new(terminal);
        prompts = new(terminal);
        // Programs may not write the clipboard or raise notifications.
        terminal.ConfigureOptionalFeatures(false, false, true);
        terminal.ResponseReady += (_, answer) =>
        {
            if (AnswerPolicy.Filter(answer) is { } allowed) answers.Add(allowed);
        };
        terminal.ProgramStatusChanged += (_, snapshot) => program.Update(snapshot);
        terminal.Invalidated += (_, _) => invalidated = true;
        terminal.Bell += (_, _) => Bells++;
    }

    internal byte[][] TakeAnswers()
    {
        if (answers.Count == 0) return [];
        byte[][] taken = [.. answers];
        answers.Clear();
        return taken;
    }

    /// <summary>Something is set that only a running program needs.</summary>
    internal bool HoldsProgramState => terminal.InputMode.KittyFlags != 0 ||
        terminal.MouseTrackingMode != TerminalMouseTrackingMode.None || Unfinished;

    private bool Unfinished => program.Current is { State: ProgramState.Working or ProgramState.Blocked };

    internal void ForgetProgram()
    {
        // The next reader tries again. Output that is cut here would lose the rest of its sequence.
        if (!boundary.Reached) return;
        // The engine alone gets this, as if the program had cleaned up. It pops every keyboard level of this screen.
        if (terminal.InputMode.KittyFlags != 0) terminal.Feed("\e[<99u"u8);
        terminal.Feed("\e[?1000l\e[?1002l\e[?1003l\e[?1006l"u8);
        // Not ProgramStatusProcessExited: after it the engine takes no report of the next program.
        if (Unfinished) terminal.Feed("\e]7501;state=clear\e\\"u8);
    }

    internal void ProgramExited()
    {
        synchronized.Release();
        terminal.ProgramStatusProcessExited();
    }

    internal TerminalSignals ReadSignals() => new(new((int)terminal.InputMode.KittyFlags & AnswerPolicy.KeyboardFlags,
        terminal.MouseTrackingMode switch
        {
            TerminalMouseTrackingMode.Button => TerminalMouse.Buttons,
            TerminalMouseTrackingMode.ButtonEvent => TerminalMouse.Drag,
            TerminalMouseTrackingMode.AllMotion => TerminalMouse.Motion,
            _ => TerminalMouse.None
        }, terminal.SgrMouse, terminal.InputMode.Win32InputMode), Links());

    internal TerminalPrompts ReadPrompts() => prompts.Read(Offset);

    internal void Send(string input) => lines.Send(input);

    /// <summary>
    /// The shell waits at its prompt: the newest prompt of the main screen is on the row of the cursor, and it was drawn
    /// after the last line that was sent. Every doubt says no: a wrapped or multi-line prompt, a continuation prompt, a
    /// shell that marks no prompts.
    /// </summary>
    internal bool AtPrompt
    {
        get
        {
            if (!lines.Answered || terminal.AlternateBufferActive) return false;
            var read = ReadPrompts();
            var cursor = read.History + terminal.CursorY;
            // Erasing the screen keeps the marks of its rows, so a mark on an empty row below the cursor is no prompt.
            return read.Rows.Contains(cursor) &&
                read.Rows.Where(row => row > cursor).All(row => Empty(row - read.History));
        }
    }

    private bool Empty(int y)
    {
        var row = terminal.Buffer.GetRow(y);
        for (var x = 0; x < terminal.Columns; x++)
            if (!string.IsNullOrWhiteSpace(row[x].Text)) return false;
        return true;
    }

    // Each reader gets its own array, as for the frame.
    private TerminalLink[]? Links() =>
        (synchronized.Current is null ? links.Read(Offset) : heldLinks)?.ToArray();

    internal void Feed(ReadOnlySpan<byte> bytes)
    {
        int opening = synchronized.FindOpening(bytes);
        if (opening >= 0)
        {
            if (opening > 0) Apply(bytes[..opening]);
            if (!Updating())
            {
                heldLinks = links.Read(Offset);
                synchronized.Hold(Capture());
            }
            bytes = bytes[opening..];
        }
        Apply(bytes);
        if (synchronized.Current is not null && !Updating()) synchronized.Release();
    }

    // The engine does not say whether an update is open, but it reports no change while one is.
    private bool Updating()
    {
        invalidated = false;
        terminal.Feed(ReadOnlySpan<byte>.Empty);
        return !invalidated;
    }

    private void Apply(ReadOnlySpan<byte> bytes)
    {
        terminal.Feed(bytes);
        boundary.Follow(bytes);
        lines.Follow(bytes);
        if (terminal.AlternateBufferActive || main.HistoryCount < pages.Count) pages.Clear();
        Offset += bytes.Length;
        Retain(new(Offset, bytes.ToArray()));
    }

    internal void Resize(int width, int height)
    {
        terminal.Resize(width, height);
        synchronized.Release();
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
        // A held frame is shared, so each reader gets its own arrays.
        var frame = synchronized.Current is { } held
            ? held with { Runs = [.. held.Runs], History = [.. held.History] }
            : Capture();
        bool gap = after >= 0 && after != frame.Offset && after != earliest &&
            !changes.Any(change => change.Offset == after);
        TerminalChange[] continuation = after < 0 || gap
            ? []
            : changes.Where(change => change.Offset > after && change.Offset <= frame.Offset)
                .Select(change => change with { Bytes = (byte[])change.Bytes.Clone() }).ToArray();
        return frame with { Gap = gap, Changes = continuation };
    }

    private TerminalFrame Capture()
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
        return new(Offset, terminal.Columns, terminal.Rows, terminal.CursorX, terminal.CursorY,
            terminal.CursorVisible, terminal.AlternateBufferActive,
            false, runs.ToArray(), history, terminal.ApplicationCursorKeys, terminal.BracketedPaste,
            [], terminal.CursorStyle, terminal.CursorStyle != 0 && terminal.CursorBlinking);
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
