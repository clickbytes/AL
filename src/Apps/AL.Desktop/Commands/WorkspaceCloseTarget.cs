namespace AL.Desktop;

// Ctrl+Shift+W and the palette close the active tool first. A palette item retains the
// original tool or screen so an intervening navigation cannot close its replacement.
internal readonly record struct WorkspaceCloseTarget(string? Tool, Guid? Screen)
{
    internal bool Available => Tool is not null || Screen.HasValue;

    internal WorkspaceCommand? Command(Func<Task> close)
    {
        if (Tool is not null) return new($"Close {Tool}", "Ctrl+Shift+W", close);
        return Screen.HasValue ? new("Detach screen", "Ctrl+Shift+W", close, "detach tab") : null;
    }
}
