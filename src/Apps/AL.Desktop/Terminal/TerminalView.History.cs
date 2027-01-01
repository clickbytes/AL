using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed partial class TerminalView
{
    private SessionController? source;
    private (Guid Host, Guid Session, long Epoch, long Activation) sourceId;
    private bool pinned;
    private bool loading;
    private bool complete;
    private long revision;

    // Read at the key press: the program can change its modes without new output.
    internal TerminalInputModes InputModes => source?.Signals.Input ?? TerminalInputModes.Default;

    internal bool CanLoadEarlier => !loading && !complete && source is not null &&
        frame is { Alternate: false, History.Length: >= TerminalHistoryPage.Limit and < TerminalHistoryPage.Capacity };

    internal void ShowLive(SessionController controller)
    {
        var current = controller.Current;
        var identity = (controller.Generation, current?.Id ?? Guid.Empty, current?.Epoch ?? 0, controller.Activation);
        var next = controller.Frame;
        var sameTerminal = source == controller && sourceId == identity && next is not null;
        if (!sameTerminal || next!.Alternate ||
            next.Columns != frame?.Columns || next.Rows != frame?.Rows)
        {
            ResetPaging();
            source = controller;
            sourceId = identity;
            // A full-screen program redraws all the time, and that must not remove a message.
            if (frame is not null && sameTerminal) Replace(null);
            else if (frame is not null) Show(null);
        }
        if (pinned && historyOffset != 0)
        {
            unseenOutput |= next?.Offset != frame?.Offset;
            UpdateFeedback();
            return;
        }
        ResetPaging();
        Show(next);
    }

    private void ResetPaging()
    {
        revision++;
        if (loading) Feedback.StopReadingHistory();
        pinned = loading = complete = false;
    }

    private void ResumeLive()
    {
        if (!pinned || source is null) return;
        ResetPaging();
        historyOffset = 0;
        selection = null;
        Show(source.Frame);
    }

    // Cancellation discards a late reply. Interrupting a shared IPC lane mid-read
    // would disconnect input and other operations using that lane.
    internal async Task LoadEarlierAsync(int overshoot = 0, string? find = null, Func<bool>? stillCurrent = null,
        int wanted = 0)
    {
        if (!CanLoadEarlier || frame is not { } current || source is null) return;
        var ticket = revision;
        pinned = loading = true;
        using var indication = find is null ? Feedback.ReadingHistory() : null;
        var pages = new Stack<string[]>();
        var loaded = current.History.Length;
        try
        {
            while (loaded < TerminalHistoryPage.Capacity)
            {
                var page = await source.ReadHistoryAsync(current.Offset, loaded);
                if (ticket != revision || frame != current || stillCurrent?.Invoke() == false) return;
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
        frame = current with { History = [..pages.SelectMany(rows => rows), ..current.History] };
        var added = loaded - current.History.Length;
        historyOffset += Math.Min(overshoot, added);
        CellPoint Shift(CellPoint p) => p with { Row = p.Row + added };
        if (selection is { } range) selection = new(Shift(range.Start), Shift(range.End));
        SearchFrameChanged?.Invoke(frame);
        UpdateFeedback(userAction: true);
        InvalidateVisual();
    }
}
