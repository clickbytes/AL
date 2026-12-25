using Avalonia.Controls;

namespace AL.Desktop;

/// <summary>Ends one terminal. Every command that ends a single terminal asks with the same words.</summary>
internal static class TerminalEnder
{
    internal static Task<bool> ConfirmAsync(Window owner, TerminalTheme theme, int? processId) =>
        ConfirmationDialog.ShowAsync(owner, theme, "End terminal?",
            $"The shell{(processId is { } pid ? $" (PID {pid})" : "")} and its child processes will be terminated.",
            "End terminal", ConfirmationKind.Destructive, WorkspaceIcon.Stop);

    /// <param name="holder">The controller that shows the terminal, or any controller of the window.</param>
    /// <param name="onlyIfIdle">True when nobody was asked: the host then refuses while a program runs.</param>
    internal static Task<EndResult> EndAsync(SessionController holder, Guid id, bool onlyIfIdle,
        Func<AL.Session.Contracts.SessionInfo, bool>? stillSame = null) => holder.EndAsync(id, onlyIfIdle, stillSame);
}
