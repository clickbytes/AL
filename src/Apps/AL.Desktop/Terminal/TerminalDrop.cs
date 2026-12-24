namespace AL.Desktop;

/// <summary>Types dropped paths into the terminal of a pane, or says in the pane why it cannot.</summary>
internal static class TerminalDrop
{
    internal const string ReadOnly = "Read-only. Take control to drop files.";

    /// <param name="target">The terminal that the pane may write to, when there is one.</param>
    internal static Task RunAsync(TerminalView view, SessionController owner, SessionTarget? target,
        Func<bool> current, IReadOnlyList<string> paths, Action<string> failed)
    {
        if (owner.Current is not { Exited: false } session) return Task.CompletedTask;
        if (!session.CanWrite) return Refuse(view, ReadOnly);
        if (target is not { } writer) return Task.CompletedTask;
        var dropped = DroppedPaths.For(session.Shell, paths);
        if (dropped.Text is not { } text) return Refuse(view, dropped.Refusal!);
        return TerminalPaste.RunAsync(view, owner, writer, current, () => Task.FromResult<string?>(text), failed);
    }

    private static Task Refuse(TerminalView view, string reason)
    {
        view.Feedback.Announce(reason, failed: true);
        return Task.CompletedTask;
    }
}
