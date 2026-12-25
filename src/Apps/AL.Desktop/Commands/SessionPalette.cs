using AL.Session.Contracts;

namespace AL.Desktop;

internal static class SessionPalette
{
    internal static IEnumerable<WorkspaceCommand> Catalog(Func<Task> browse, Func<Task> rename)
    {
        yield return new("Open session…", "", browse, "browse sessions resume", PaletteCategory.Session,
            Id: "session.browse");
        yield return new("Rename session…", "", rename, "rename workspace", PaletteCategory.Session, Id: "session.rename");
    }

    internal static IEnumerable<WorkspaceCommand> Saved(IEnumerable<(Guid Id, string Name)> sessions,
        Func<Guid, Task> open)
    {
        foreach (var (id, name) in sessions)
            yield return new($"Open session · {name}", "", () => open(id), "resume", PaletteCategory.Session,
                Id: "session.open", TargetId: id, PerObject: true);
    }

    internal static IEnumerable<WorkspaceCommand> LaunchOptions(Func<Task> chooseShell, Func<Task> discover,
        Func<Task> review, Func<Task> chooseDomain)
    {
        yield return new("Choose default shell…", "", chooseShell);
        yield return new("Find installed command-line tools…", "", discover, "discover");
        yield return new("Continue the saved conversation or connection…", "", review,
            "resume review saved tool codex claude ssh", PaletteCategory.Session);
        yield return new("Limit group…", "", chooseDomain, "choose admission domain");
    }

    internal static IEnumerable<WorkspaceCommand> Terminals(IEnumerable<SessionInfo> sessions, Func<Guid, Task> select,
        IEnumerable<string> shells, string? preferred, Func<string, Task> launch, Func<string, string> shellName,
        Func<string, string>? choiceName = null)
    {
        foreach (var session in sessions.Where(item => !item.Exited))
            yield return new($"Show terminal · {shellName(session.Shell)}", "", () => select(session.Id),
                "switch to open", PaletteCategory.Terminal, $"PID {session.ProcessId}",
                Id: "terminal.switch", TargetId: session.Id, PerObject: true);
        foreach (var shell in shells)
        {
            if (shell == preferred) continue;
            var label = (choiceName ?? shellName)(shell);
            yield return new($"New screen with {label}", "", () => launch(shell), $"profile new tab {label}",
                PaletteCategory.Screen, Id: "profile.open", Variant: shell);
        }
    }
}
