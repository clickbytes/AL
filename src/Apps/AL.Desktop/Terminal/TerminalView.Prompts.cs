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
    // Set while a prompt key waits to learn whether the terminal has marks.
    private HeldKeys? held;

    /// <summary>
    /// The longest that typed input waits for that answer. The host can be busy with another operation, and a key
    /// such as Ctrl+C must not wait for it. A prompt key that waited this long is not sent.
    /// </summary>
    internal TimeSpan PromptKeyHold { get; set; } = TimeSpan.FromMilliseconds(400);

    // The prompt keys and what was typed after them. They go to the program together and in order.
    private sealed class HeldKeys((Guid, Guid, long, long) source)
    {
        internal (Guid, Guid, long, long) Source => source;
        internal List<(string Text, bool Prompt)> Keys { get; } = [];
        internal TaskCompletionSource Released { get; } = new();
    }

    private HeldKeys? Held => held is { } waiting && waiting.Source == sourceId ? waiting : null;

    // A paste or a drop must not overtake keys that wait for a prompt key, and it belongs to the terminal it was
    // asked in. False when the view shows another terminal by then.
    internal async Task<bool> AfterHeldKeysAsync()
    {
        if (Held is not { } waiting) return true;
        await waiting.Released.Task;
        return sourceId == waiting.Source;
    }

    private void PressPromptKey(bool previous, string? key)
    {
        if (Held is { } waiting)
        {
            if (key is not null) waiting.Keys.Add((key, true));
            return;
        }
        _ = AskForPromptKeyAsync(previous, key);
    }

    private async Task AskForPromptKeyAsync(bool previous, string? key)
    {
        var keys = held = new(sourceId);
        if (key is not null) keys.Keys.Add((key, true));
        _ = ReleaseLateAsync(keys);
        try { await JumpToPromptAsync(previous, noMarks => Release(keys, noMarks)); }
        finally { Release(keys, toProgram: false); }
    }

    private async Task ReleaseLateAsync(HeldKeys keys)
    {
        await Task.WhenAny(keys.Released.Task, Task.Delay(PromptKeyHold));
        Release(keys, toProgram: false);
    }

    // Keys that were typed for another terminal than the one now shown are dropped.
    private void Release(HeldKeys keys, bool toProgram)
    {
        if (keys.Released.Task.IsCompleted) return;
        if (held == keys) held = null;
        if (sourceId == keys.Source)
            foreach (var (text, prompt) in keys.Keys)
                if (toProgram || !prompt) _ = DispatchInputAsync(text);
        keys.Released.SetResult();
    }

    /// <summary>The command of the palette. It moves the view and never sends a key.</summary>
    internal Task JumpToPromptAsync(bool previous) => JumpToPromptAsync(previous, answered: null);

    // answered learns once, before any history is loaded, whether the program has no marked prompts.
    private async Task JumpToPromptAsync(bool previous, Action<bool>? answered)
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
            var (found, noMarks) = await PromptRowsAsync();
            answered?.Invoke(noMarks);
            if (found is null || frame is not { Alternate: false } current) return;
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
    private async Task<(PromptRows? Rows, bool NoMarks)> PromptRowsAsync()
    {
        var asked = sourceId;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (promptRows is { } known && known.Source == asked && known.Offset == frame?.Offset) return (known, false);
            var reply = await source!.ReadPromptsAsync();
            if (reply is null || sourceId != asked || frame is not { } current) return (null, false);
            unmarked = reply is { Alternate: false, Rows.Length: 0 } ? asked : null;
            if (reply.Alternate || reply.Rows.Length == 0)
            {
                Feedback.Announce("NO PROMPT MARKERS");
                return (null, true);
            }
            if (current.Offset == reply.Offset)
                return (promptRows = new(asked, current.Offset, reply.History, reply.Rows), false);
            // Rows keep their numbers while the history only grows, until it is full and drops the oldest.
            if (pinned && pagedHistory.Offset == current.Offset && reply.History >= pagedHistory.Rows &&
                reply.History < TerminalHistoryPage.Capacity)
                return (promptRows = new(asked, current.Offset, pagedHistory.Rows, reply.Rows), false);
            await Task.Delay(100);
        }
        Feedback.Announce("OUTPUT IS STILL ARRIVING · TRY AGAIN");
        return (null, false);
    }
}
