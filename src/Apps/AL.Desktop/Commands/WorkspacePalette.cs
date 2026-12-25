namespace AL.Desktop;

internal static class WorkspacePalette
{
    internal static IEnumerable<WorkspaceCommand> Resources(Func<Task> open, Func<Task> manage)
    {
        yield return new("Resources", "", open, "open", PaletteCategory.App, Id: "resources.open");
        yield return new("Projects & budgets…", "", manage, "resource manager project budgets cpu limits",
            PaletteCategory.App, Id: "resources.manage");
    }

    internal static IEnumerable<WorkspaceCommand> Settings(
        IEnumerable<SettingsFieldCatalog.Entry> entries, Func<SettingsTarget, Task> open,
        Func<SettingsTarget, bool> available)
    {
        foreach (var entry in entries)
            yield return new WorkspaceCommand(entry.Label, "", () => open(entry.Target), entry.Aliases,
                PaletteCategory.App, Id: entry.CommandId,
                IdentityAlias: entry.CommandId == "settings.theme")
                .When(() => available(entry.Target));
    }

    internal static IEnumerable<WorkspaceCommand> TabVisibility(bool sessionsVisible, Action<bool> showSessions)
    {
        yield return new(sessionsVisible ? "Hide session tabs" : "Show session tabs", "", () =>
        {
            showSessions(!sessionsVisible);
            return Task.CompletedTask;
        }, Category: PaletteCategory.Window, Id: "window.sessionTabs");
    }

    internal static IEnumerable<WorkspaceCommand> Recovery(Func<Task> save, Func<Task> recover, Func<Task> settings)
    {
        yield return new("Save layout…", "", save, "session layout", PaletteCategory.Session, Id: "layout.save");
        yield return new("Recover this session…", "", recover, "restore host history", PaletteCategory.Session);
        yield return new("Folder and tool after a restart…", "", settings, "session recovery settings resume",
            PaletteCategory.Session);
    }

    internal static IEnumerable<WorkspaceCommand> Archives(Func<Task> keep, string? keepBlocked, Func<Task> view,
        Func<Task> delete)
    {
        yield return new("Keep the terminal text…", "", keep, "archive history save scrollback",
            PaletteCategory.Terminal, UnavailableReason: keepBlocked);
        yield return new("View the kept text", "", view, "archive history read scrollback", PaletteCategory.Terminal);
        yield return new("Delete the kept text…", "", delete, "archive history remove scrollback",
            PaletteCategory.Terminal, Id: "archive.delete");
    }
}
