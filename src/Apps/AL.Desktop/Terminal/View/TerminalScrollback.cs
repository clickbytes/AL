using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>
/// Another frame is on the screen. Changed says that it is not the same object, and Reset that it is another screen,
/// so nothing about the old rows holds.
/// </summary>
internal readonly record struct FrameChange(TerminalFrame? Next, bool Changed, bool Reset);

/// <summary>What the view does when its scrollback changes what is on the screen.</summary>
internal sealed class ScrollbackHooks
{
    public required Action<FrameChange> Replaced { get; init; }
    public required Action RefreshLink { get; init; }
    public required Action<TerminalFrame?> SearchFrameChanged { get; init; }
    public required Action Redraw { get; init; }
}

/// <summary>
/// Which rows of one terminal the view shows: the live screen or a place in the history, the earlier pages that were
/// read, the view that stays put while output arrives, and the lines that arrived below it.
/// </summary>
internal sealed class TerminalScrollback(TerminalSurface surface, TerminalSelection selection, PaneFeedback feedback,
    ScrollbackHooks hooks)
{
    private SessionController? source;
    private (Guid Host, Guid Session, long Epoch, long Activation) sourceId;
    private bool pinned;
    private bool loading;
    private bool complete;
    private long revision;
    private int newLines;
    private bool unseenOutput;
    // The history rows at the offset of a frame that was loaded further back.
    private (long Offset, int Rows) pagedHistory = (-1, 0);

    /// <summary>How many rows the view is above the live screen.</summary>
    internal int Offset { get; private set; }
    /// <summary>The session that the shown terminal belongs to.</summary>
    internal SessionController? Source => source;
    /// <summary>The terminal that is shown. It changes with the host, the session, the writer and the tab.</summary>
    internal (Guid Host, Guid Session, long Epoch, long Activation) Identity => sourceId;
    /// <summary>New output does not move the view.</summary>
    internal bool Pinned => pinned;
    internal (long Offset, int Rows) PagedHistory => pagedHistory;

    // Read at the key press: the program can change its modes without new output.
    internal TerminalInputModes InputModes => source?.Signals.Input ?? TerminalInputModes.Default;

    internal bool CanLoadEarlier => !loading && !complete && source is not null &&
        surface.Frame is
        { Alternate: false, History.Length: >= TerminalHistoryPage.Limit and < TerminalHistoryPage.Capacity };

    internal void ShowLive(SessionController controller)
    {
        var current = controller.Current;
        var identity = (controller.Generation, current?.Id ?? Guid.Empty, current?.Epoch ?? 0, controller.Activation);
        var next = controller.Frame;
        var sameTerminal = source == controller && sourceId == identity && next is not null;
        if (!sameTerminal || next!.Alternate ||
            next.Columns != surface.Frame?.Columns || next.Rows != surface.Frame?.Rows)
        {
            ResetPaging();
            source = controller;
            sourceId = identity;
            // A full-screen program redraws all the time, and that must not remove a message.
            if (surface.Frame is not null && sameTerminal) Replace(null);
            else if (surface.Frame is not null) Show(null);
        }
        if (pinned && Offset != 0)
        {
            unseenOutput |= next?.Offset != surface.Frame?.Offset;
            Report();
            return;
        }
        ResetPaging();
        Show(next);
    }

    internal void Show(TerminalFrame? next)
    {
        if (next is null) feedback.Reset();
        Replace(next);
    }

    private void Replace(TerminalFrame? next)
    {
        var frame = surface.Frame;
        var changed = !ReferenceEquals(frame, next);
        var reset = false;
        if (next is null || frame is null || next.Alternate != frame.Alternate || next.Gap)
        {
            reset = true;
            Offset = 0;
            selection.Clear();
        }
        else if (next.Offset != frame.Offset)
        {
            selection.Clear();
            var change = next.History.Length - frame.History.Length;
            if (Offset != 0)
            {
                Offset = Math.Clamp(Offset + change, 0, next.History.Length);
                if (next.Columns == frame.Columns && next.Rows == frame.Rows)
                {
                    if (change > 0) newLines += change;
                    else if (change == 0 && !frame.History.SequenceEqual(next.History)) unseenOutput = true;
                }
            }
        }
        surface.Frame = next;
        hooks.Replaced(new(next, changed, reset));
    }

    /// <summary>Says in the pane where the view is and what is selected.</summary>
    internal void Report(bool userAction = false)
    {
        hooks.RefreshLink();
        if (Offset == 0)
        {
            unseenOutput = false;
            newLines = 0;
        }
        feedback.Update(surface.Frame, selection.Range, Offset, userAction, newLines, unseenOutput);
    }

    /// <summary>Moves the view up by a number of rows, or down when it is negative.</summary>
    internal void Scroll(int rows)
    {
        if (surface.Frame is not { Alternate: false } frame)
            return;
        var wanted = Offset + rows;
        Offset = Math.Clamp(wanted, 0, frame.History.Length);
        if (Offset == 0) ResumeLive();
        else if (rows > 0 && (Offset == frame.History.Length || !pinned))
            _ = LoadEarlierAsync(Math.Max(0, wanted - Offset));
        Report(userAction: true);
        hooks.Redraw();
    }

    internal void ScrollToBottom() => Scroll(-Offset);

    /// <summary>Puts the row that many rows above the live screen at the top, and reads the pages for it.</summary>
    internal async Task MoveUpToAsync(int target)
    {
        if (surface.Frame is not { Alternate: false } current) return;
        // New output must not move a view that is this far back.
        pinned |= current.History.Length >= TerminalHistoryPage.Limit;
        var loaded = current.History.Length;
        Offset = Math.Min(target, loaded);
        if (target > loaded) await LoadEarlierAsync(target - loaded, wanted: target);
        Report(userAction: true);
        hooks.Redraw();
    }

    /// <summary>A search result stays where it is while output arrives. Reveal also moves the view to it.</summary>
    internal void Reveal(CellSelection hit, bool reveal)
    {
        if (surface.Frame is not { Alternate: false } current) return;
        var above = hit.First.Row < current.History.Length;
        var topRow = current.History.Length - Offset;
        if (reveal && (hit.First.Row < topRow || hit.First.Row >= topRow + current.Rows))
            Offset = Math.Clamp(current.History.Length - hit.First.Row + current.Rows / 2, 0, current.History.Length);
        // As after a jump to a prompt: a full history drops rows, and that must not move the match.
        if (above && Offset != 0) pinned |= current.History.Length >= TerminalHistoryPage.Limit;
        if (reveal)
        {
            Report();
            // A match on the live screen needs no held view. Loaded earlier pages keep theirs.
            if (!above && !loading && current.History.Length <= TerminalHistoryPage.Limit) ResumeLive();
        }
    }

    /// <summary>What is typed goes to the live screen, so the view returns to it without a selection.</summary>
    internal void ReturnForInput()
    {
        if (Offset == 0 && !selection.Exists) return;
        // The PTY will invalidate the view when it echoes. Avoid repainting the old frame.
        ResumeLive();
        Offset = 0;
        selection.Clear();
        Report(userAction: true);
        hooks.Redraw();
    }

    private void ResetPaging()
    {
        revision++;
        if (loading) feedback.StopReadingHistory();
        pinned = loading = complete = false;
    }

    private void ResumeLive()
    {
        if (!pinned || source is null) return;
        ResetPaging();
        Offset = 0;
        selection.Clear();
        Show(source.Frame);
    }

    // Cancellation discards a late reply. Interrupting a shared IPC lane mid-read
    // would disconnect input and other operations using that lane.
    internal async Task LoadEarlierAsync(int overshoot = 0, string? find = null, Func<bool>? stillCurrent = null,
        int wanted = 0)
    {
        if (!CanLoadEarlier || surface.Frame is not { } current || source is null) return;
        var ticket = revision;
        pinned = loading = true;
        using var indication = find is null ? feedback.ReadingHistory() : null;
        var pages = new Stack<string[]>();
        var loaded = current.History.Length;
        try
        {
            while (loaded < TerminalHistoryPage.Capacity)
            {
                var page = await source.ReadHistoryAsync(current.Offset, loaded);
                if (ticket != revision || surface.Frame != current || stillCurrent?.Invoke() == false) return;
                if (page is null || page.Evicted || page.Rows.Length == 0)
                {
                    complete = true;
                    break;
                }
                pages.Push(page.Rows);
                loaded += page.Rows.Length;
                complete = page.First == 0;
                pagedHistory = (current.Offset, page.Total);
                if (complete || loaded >= wanted && (string.IsNullOrEmpty(find) ||
                    page.Rows.Any(row => row.Contains(find, StringComparison.OrdinalIgnoreCase)))) break;
            }
        }
        finally
        {
            if (ticket == revision)
            {
                loading = false;
                pinned = current.History.Length > TerminalHistoryPage.Limit;
            }
        }
        if (pages.Count == 0) return;
        pinned = true;
        var frame = current with { History = [..pages.SelectMany(rows => rows), ..current.History] };
        surface.Frame = frame;
        var added = loaded - current.History.Length;
        Offset += Math.Min(overshoot, added);
        selection.MoveDown(added);
        hooks.SearchFrameChanged(frame);
        Report(userAction: true);
        hooks.Redraw();
    }
}
