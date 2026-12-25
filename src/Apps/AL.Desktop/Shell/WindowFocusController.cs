using Avalonia.Controls;

namespace AL.Desktop;

internal static class WindowFocusController
{
    internal static void Restore(WorkspaceToolHost tools, TerminalView terminal, bool attached, Control start, Control resume)
    {
        if (tools.IsVisible) tools.Focus();
        else if (attached) terminal.Focus();
        else if (!start.Focus()) resume.Focus();
    }

    /// <summary>Says where keys go when that is not a terminal. Null while they go to one.</summary>
    internal static string? InputDestination(bool searching, bool commands, bool palette, string? tool, SessionController input)
    {
        if (searching) return "Keys go to Find";
        if (commands) return $"Keys go to the {CommandsPanel.ConsoleName}";
        if (palette) return "Keys go to Palette";
        return tool ?? input.Current switch
        {
            null or { Exited: true } => "No terminal",
            _ when input.Busy => "Paused",
            { CanWrite: false } => "Read-only",
            _ when input.CanWrite => null,
            _ => "Syncing"
        };
    }
}
