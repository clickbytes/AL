namespace AL.Desktop;

internal static class WindowFocusController
{
    internal static void Restore(WorkspaceToolHost tools, TerminalView terminal, bool attached)
    {
        if (tools.IsVisible) tools.Focus();
        else if (attached) terminal.Focus();
    }

    /// <summary>Says where keys go when that is not a terminal. Null while they go to one.</summary>
    /// <param name="surface">The surface that holds the keys, if one does.</param>
    internal static string? InputDestination(InputScope? surface, SessionController input) =>
        surface?.Destination ?? PaneHeader.PendingRole(input) ?? input.Current switch
        {
            null or { Exited: true } => "No terminal",
            _ when input.Busy => "Paused",
            { CanWrite: false } => "Read-only",
            _ when input.CanWrite => null,
            _ => "Syncing"
        };
}
