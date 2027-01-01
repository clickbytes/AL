using AL.Session.Contracts;

namespace AL.Desktop;

internal enum DevShell { Other, PowerShell, Cmd, Ssh }

internal static class DevShells
{
    // SessionInfo.Shell is the profile key ("powershell", "pwsh", "cmd", "ssh", ...).
    internal static DevShell Classify(string? shell) => shell?.ToLowerInvariant() switch
    {
        "powershell" or "pwsh" => DevShell.PowerShell,
        "cmd" => DevShell.Cmd,
        "ssh" => DevShell.Ssh,
        _ => DevShell.Other
    };
}

// Keep the writer approved for this run. Reattaching the pane cannot redirect a command into another process.
internal sealed class DevTerminal(Guid id, SessionController controller, TerminalView view, PaneFooter footer,
    Func<IReadOnlyList<TerminalResourceSample>> history, bool focused, Func<bool> current)
{
    private readonly SessionTarget? writer = controller.ActiveWriter;
    internal bool Current => current();
    internal Guid Id { get; } = id;
    internal SessionController Controller { get; } = controller;
    internal TerminalView View { get; } = view;
    internal PaneFooter Footer { get; } = footer;
    internal bool IsFocused { get; } = focused;

    internal SessionInfo? Session => Controller.Current;
    internal DevShell Shell => DevShells.Classify(Session?.Shell);
    internal bool IsRemote => Shell == DevShell.Ssh;
    internal bool CanWrite => Current && HasWriter(writer, Controller.ActiveWriter);

    internal static bool HasWriter(SessionTarget? captured, SessionTarget? active) =>
        captured.HasValue && captured == active;

    // "PowerShell 7 · PID 1234"
    internal string Label => Session is { } session
        ? $"{WorkspaceStyle.ProfileLabel(session.Shell)} · PID {session.ProcessId}" : "No terminal";

    // Resource samples of the last five minutes, oldest first (the same series the footer graphs use).
    internal IReadOnlyList<TerminalResourceSample> History => history();

    // Sends text to the terminal input exactly as if it were typed. Include "\r" to press Enter.
    internal Task<bool> TypeAsync(string text) =>
        CanWrite && writer is { } target ? Controller.WriteAsync(text, target) : Task.FromResult(false);

    internal Task<TerminalResourceSnapshot> ReadSnapshotAsync(CancellationToken cancellation) =>
        Current && Session is { } session
            ? Controller.ReadResourcesAsync(session.Id, Controller.ActiveWriter, null, cancellation)
            : Task.FromException<TerminalResourceSnapshot>(new InvalidOperationException("No terminal."));

    // Short message in the pane footer; failures stay a little longer.
    internal void Notify(string message, bool failed = false)
    {
        if (Current) View.Feedback.Announce(message, failed, TimeSpan.FromSeconds(failed ? 12 : 8));
    }
}
