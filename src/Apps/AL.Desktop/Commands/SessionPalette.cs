using AL.Session.Contracts;

namespace AL.Desktop;

internal static class SessionPalette
{
    internal static IEnumerable<WorkspaceCommand> Catalog(Func<Task> manager, Func<Task> browse, Func<Task> rename)
    {
        yield return new("Session Manager", "", manager, "hosts reopen startup previous terminals");
        yield return new("Browse sessions", "", browse);
        yield return new("Rename session…", "", rename);
    }

    internal static IEnumerable<WorkspaceCommand> LaunchOptions(Func<Task> chooseShell, Func<Task> discover,
        Func<Task> review, Func<Task> chooseDomain)
    {
        yield return new("Choose default shell…", "", chooseShell);
        yield return new("Discover command-line tools", "", discover);
        yield return new("Review saved tool…", "", review, "resume conversation codex claude ssh");
        yield return new("Choose admission domain…", "", chooseDomain);
    }

    internal static IEnumerable<WorkspaceCommand> Terminals(IEnumerable<SessionInfo> sessions, Func<Guid, Task> select,
        IEnumerable<string> shells, string? preferred, Func<string, Task> launch, Func<string, string> shellName)
    {
        foreach (var session in sessions)
            yield return new($"Switch to {shellName(session.Shell)} · {session.ProcessId}", "", () => select(session.Id));
        foreach (var shell in shells)
        {
            if (shell == preferred) continue;
            var label = shellName(shell);
            yield return new($"Open profile · {label}", "", () => launch(shell), $"new tab {label}");
        }
    }
}
