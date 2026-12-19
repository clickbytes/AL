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

    internal static string InputTarget(bool searching, bool commands, bool palette, string? tool, SessionController input)
    {
        if (searching) return "Find";
        if (commands) return "Commands";
        if (palette) return "Palette";
        return tool ?? (input.Current switch
        {
            null => "No session",
            { Exited: true } => "Session ended",
            _ when input.Busy => "Paused",
            { CanWrite: false } => "Read-only",
            _ when input.CanWrite => "Terminal",
            _ => "Synchronizing"
        });
    }
}
