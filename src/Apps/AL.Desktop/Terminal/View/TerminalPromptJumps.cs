using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>
/// Jumps between the prompts that the shell marks, and the keys that wait while a prompt key asks for the marks.
/// A program can forge the marks, and they only move the view.
/// </summary>
internal sealed class TerminalPromptJumps(TerminalSurface surface, TerminalScrollback scrollback, PaneFeedback feedback,
    Func<string, Task> type)
{
    private sealed record PromptRows((Guid, Guid, long, long) Source, long Offset, int History, int[] Rows);

    private PromptRows? promptRows;
    // The terminal that had no marks when it was last asked. Its program gets the keys, and the command asks again.
    private (Guid, Guid, long, long)? unmarked;
    // Set while a prompt key waits to learn whether the terminal has marks.
    private HeldKeys? held;

    /// <summary>The marks are being asked for, or the view is on its way to one.</summary>
    internal bool Jumping { get; private set; }

    /// <summary>
    /// The longest that typed input waits for that answer. The host can be busy with another operation, and a key
    /// such as Ctrl+C must not wait for it. A prompt key that waited this long is not sent.
    /// </summary>
    internal TimeSpan KeyHold { get; set; } = TimeSpan.FromMilliseconds(400);

    // The prompt keys and what was typed after them. They go to the program together and in order.
    internal sealed class HeldKeys((Guid, Guid, long, long) source)
    {
        internal (Guid, Guid, long, long) Source => source;
        internal List<(string Text, bool Prompt)> Keys { get; } = [];
        internal TaskCompletionSource Released { get; } = new();
    }

    private HeldKeys? Held => held is { } waiting && waiting.Source == scrollback.Identity ? waiting : null;

    /// <summary>A prompt key is for AL, unless the terminal had no marked prompts.</summary>
    internal bool TakesKeys => unmarked != scrollback.Identity;

    /// <returns>True when the text waits behind a prompt key.</returns>
    internal bool Keep(string text)
    {
        if (Held is not { } waiting) return false;
        waiting.Keys.Add((text, false));
        return true;
    }

    // A paste or a drop must not overtake keys that wait for a prompt key, and it belongs to the terminal it was
    // asked in. False when the view shows another terminal by then.
    internal async Task<bool> AfterHeldKeysAsync()
    {
        if (Held is not { } waiting) return true;
        await waiting.Released.Task;
        return scrollback.Identity == waiting.Source;
    }

    /// <param name="key">What the program gets for this key if the terminal turns out to have no marks.</param>
    internal void Press(bool previous, string? key)
    {
        if (Held is { } waiting)
        {
            if (key is not null) waiting.Keys.Add((key, true));
            return;
        }
        _ = AskAsync(previous, key);
    }

    /// <summary>What is typed from now on waits until Release.</summary>
    internal HeldKeys StartHolding() => held = new(scrollback.Identity);

    private async Task AskAsync(bool previous, string? key)
    {
        var keys = StartHolding();
        if (key is not null) keys.Keys.Add((key, true));
        _ = ReleaseLateAsync(keys);
        try { await JumpAsync(previous, noMarks => Release(keys, noMarks)); }
        finally { Release(keys, toProgram: false); }
    }

    private async Task ReleaseLateAsync(HeldKeys keys)
    {
        await Task.WhenAny(keys.Released.Task, Task.Delay(KeyHold));
        Release(keys, toProgram: false);
    }

    // Keys that were typed for another terminal than the one now shown are dropped.
    internal void Release(HeldKeys keys, bool toProgram)
    {
        if (keys.Released.Task.IsCompleted) return;
        if (held == keys) held = null;
        if (scrollback.Identity == keys.Source)
            foreach (var (text, prompt) in keys.Keys)
                if (toProgram || !prompt) _ = type(text);
        keys.Released.SetResult();
    }

    /// <summary>The command of the palette. It moves the view and never sends a key.</summary>
    internal Task JumpAsync(bool previous) => JumpAsync(previous, answered: null);

    // answered learns once, before any history is loaded, whether the program has no marked prompts.
    private async Task JumpAsync(bool previous, Action<bool>? answered)
    {
        if (Jumping || surface.Frame is not { } frame || scrollback.Source is null) return;
        if (frame.Alternate)
        {
            feedback.Announce("NO PROMPTS IN A FULL-SCREEN PROGRAM");
            return;
        }
        Jumping = true;
        try
        {
            var (found, noMarks) = await PromptRowsAsync();
            answered?.Invoke(noMarks);
            if (found is null || surface.Frame is not { Alternate: false }) return;
            if (PromptJump.Target(found.Rows, found.History, scrollback.Offset, previous) is not { } target)
            {
                feedback.Announce(previous ? "NO EARLIER PROMPT" : "NO LATER PROMPT");
                return;
            }
            if (target == 0) scrollback.ScrollToBottom();
            else await scrollback.MoveUpToAsync(target);
        }
        finally { Jumping = false; }
    }

    // Asked at a key press. The rows must belong to the frame on the screen, so output that arrives meanwhile
    // means asking again.
    private async Task<(PromptRows? Rows, bool NoMarks)> PromptRowsAsync()
    {
        var asked = scrollback.Identity;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (promptRows is { } known && known.Source == asked && known.Offset == surface.Frame?.Offset)
                return (known, false);
            var reply = await scrollback.Source!.ReadPromptsAsync();
            if (reply is null || scrollback.Identity != asked || surface.Frame is not { } current) return (null, false);
            unmarked = reply is { Alternate: false, Rows.Length: 0 } ? asked : null;
            if (reply.Alternate || reply.Rows.Length == 0)
            {
                feedback.Announce("NO PROMPT MARKERS");
                return (null, true);
            }
            if (current.Offset == reply.Offset)
                return (promptRows = new(asked, current.Offset, reply.History, reply.Rows), false);
            // Rows keep their numbers while the history only grows, until it is full and drops the oldest.
            var paged = scrollback.PagedHistory;
            if (scrollback.Pinned && paged.Offset == current.Offset && reply.History >= paged.Rows &&
                reply.History < TerminalHistoryPage.Capacity)
                return (promptRows = new(asked, current.Offset, paged.Rows, reply.Rows), false);
            await Task.Delay(100);
        }
        feedback.Announce("OUTPUT IS STILL ARRIVING · TRY AGAIN");
        return (null, false);
    }
}
