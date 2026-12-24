using AL.Session.Contracts;

namespace AL.Desktop;

internal static class SessionPalette
{
    internal static IEnumerable<WorkspaceCommand> Catalog(Func<Task> manager, Func<Task> browse, Func<Task> rename)
    {
        yield return new("Session Manager", "", manager, "reopen startup terminals recovery budgets", PaletteCategory.Session);
        yield return new("Browse sessions", "", browse, Category: PaletteCategory.Session, Id: "session.browse");
        yield return new("Rename session…", "", rename, "rename workspace", PaletteCategory.Session, Id: "session.rename");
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
        IEnumerable<string> shells, string? preferred, Func<string, Task> launch, Func<string, string> shellName,
        Func<string, string>? choiceName = null)
    {
        foreach (var session in sessions.Where(item => !item.Exited))
            yield return new($"Switch to {shellName(session.Shell)} · {session.ProcessId}", "", () => select(session.Id),
                "open terminal", PaletteCategory.Terminal, Id: "terminal.switch", TargetId: session.Id);
        foreach (var shell in shells)
        {
            if (shell == preferred) continue;
            var label = (choiceName ?? shellName)(shell);
            yield return new($"Open profile · {label}", "", () => launch(shell), $"new tab {label}", PaletteCategory.Screen,
                Id: "profile.open", Variant: shell);
        }
    }
}
