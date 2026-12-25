namespace AL.Desktop;

/// <summary>Types dropped paths into the terminal of a pane, or says in the pane why it cannot.</summary>
internal static class TerminalDrop
{
    internal const string ReadOnly = "Read-only. Take control to drop files.";
    internal const string FindOpen = "Close Find to drop files.";
    internal const string CommandsOpen = $"Close the {CommandsPanel.ConsoleName} to drop files.";
    internal const string PaletteOpen = "Close the palette to drop files.";
    internal const string Busy = "The terminal is busy.";
    internal const string Ended = "The terminal has ended.";

    /// <summary>A drop that is refused does not move the focus.</summary>
    /// <param name="blocked">Why the window takes no terminal input now, when it does not.</param>
    /// <param name="writer">Asked with the pane focused: where it may write, and whether that still holds.</param>
    internal static async Task RunAsync(TerminalView view, SessionController owner, string? blocked,
        IReadOnlyList<string> paths, Func<(SessionTarget Target, Func<bool> Current)?> writer, Action<string> failed)
    {
        if (blocked is not null) { Refuse(view, blocked); return; }
        if (owner.Current is not { Exited: false } session) { Refuse(view, Ended); return; }
        if (!session.CanWrite) { Refuse(view, ReadOnly); return; }
        if (owner.Busy || view.Pasting) { Refuse(view, Busy); return; }
        var dropped = DroppedPaths.For(session.Shell, paths);
        if (dropped.Text is not { } text) { Refuse(view, dropped.Refusal!); return; }
        view.Focus();
        if (!await view.AfterHeldKeysAsync()) return;
        if (writer() is not { } pane) { Refuse(view, Busy); return; }
        await TerminalPaste.RunAsync(view, owner, pane.Target, pane.Current,
            () => Task.FromResult<string?>(text), failed);
    }

    private static void Refuse(TerminalView view, string reason) => view.Feedback.Announce(reason, failed: true);
}
