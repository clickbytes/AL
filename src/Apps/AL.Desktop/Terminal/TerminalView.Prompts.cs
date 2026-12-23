using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>
/// Jumps between the prompts that the shell marks. A program can forge the marks, and they only move the view.
/// </summary>
internal sealed partial class TerminalView
{
    private sealed record PromptRows((Guid, Guid, long, long) Source, long Offset, int History, int[] Rows);

    private PromptRows? promptRows;
    // The history rows at the offset of a frame that was loaded further back.
    private (long Offset, int Rows) pagedHistory = (-1, 0);
    private bool jumping;
    // The terminal that had no marks when it was last asked. Its program gets the keys, and the command asks again.
    private (Guid, Guid, long, long)? unmarked;

    internal async Task JumpToPromptAsync(bool previous)
    {
        if (jumping || frame is null || source is null) return;
        if (frame.Alternate)
        {
            Feedback.Announce("NO PROMPTS IN A FULL-SCREEN PROGRAM");
            return;
        }
        jumping = true;
        try
        {
            if (await PromptRowsAsync() is not { } found || frame is not { Alternate: false } current) return;
            if (PromptJump.Target(found.Rows, found.History, historyOffset, previous) is not { } target)
            {
                Feedback.Announce(previous ? "NO EARLIER PROMPT" : "NO LATER PROMPT");
                return;
            }
            if (target == 0)
            {
                ScrollToBottom();
                return;
            }
            // New output must not move a view that is this far back.
            pinned |= current.History.Length >= TerminalHistoryPage.Limit;
            var loaded = current.History.Length;
            historyOffset = Math.Min(target, loaded);
            if (target > loaded) await LoadEarlierAsync(target - loaded, wanted: target);
            UpdateFeedback(userAction: true);
            InvalidateVisual();
        }
        finally { jumping = false; }
    }

    // Asked at a key press. The rows must belong to the frame on the screen, so output that arrives meanwhile
    // means asking again.
    private async Task<PromptRows?> PromptRowsAsync()
    {
        var asked = sourceId;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (promptRows is { } known && known.Source == asked && known.Offset == frame?.Offset) return known;
            var reply = await source!.ReadPromptsAsync();
            if (reply is null || sourceId != asked || frame is not { } current) return null;
            unmarked = reply is { Alternate: false, Rows.Length: 0 } ? asked : null;
            if (reply.Alternate || reply.Rows.Length == 0)
            {
                Feedback.Announce("NO PROMPT MARKERS");
                return null;
            }
            if (current.Offset == reply.Offset)
                return promptRows = new(asked, current.Offset, reply.History, reply.Rows);
            // Rows keep their numbers while the history only grows, until it is full and drops the oldest.
            if (pinned && pagedHistory.Offset == current.Offset && reply.History >= pagedHistory.Rows &&
                reply.History < TerminalHistoryPage.Capacity)
                return promptRows = new(asked, current.Offset, pagedHistory.Rows, reply.Rows);
            await Task.Delay(100);
        }
        Feedback.Announce("OUTPUT IS STILL ARRIVING · TRY AGAIN");
        return null;
    }
}
