namespace AL.Desktop;

internal static class WorkspacePalette
{
    internal static IEnumerable<WorkspaceCommand> Resources(Func<Task> open, Func<Task> manage)
    {
        yield return new("Open Resources", "", open, Category: PaletteCategory.App, Id: "resources.open");
        yield return new("Resource manager…", "", manage, "project budgets cpu limits",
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

    internal static IEnumerable<WorkspaceCommand> TabVisibility(bool sessionsVisible, bool screensVisible,
        Action<bool> showSessions, Action<bool> showScreens)
    {
        yield return new(sessionsVisible ? "Hide session tabs" : "Show session tabs", "", () =>
        {
            showSessions(!sessionsVisible);
            return Task.CompletedTask;
        });
        yield return new(screensVisible ? "Hide screen tabs" : "Show screen tabs", "", () =>
        {
            showScreens(!screensVisible);
            return Task.CompletedTask;
        });
    }

    internal static IEnumerable<WorkspaceCommand> Recovery(Func<Task> save, Func<Task> recover, Func<Task> settings)
    {
        yield return new("Save layout", "", save, "save session layout snapshot", PaletteCategory.Session, Id: "layout.save");
        yield return new("Session recovery…", "", recover, "restore host history", PaletteCategory.Session);
        yield return new("Session recovery settings…", "", settings, "folder restart resume", PaletteCategory.Session);
    }

    internal static IEnumerable<WorkspaceCommand> Archives(Func<Task>? archive, Func<Task> view, Func<Task> delete)
    {
        if (archive is not null)
            yield return new("Archive terminal text…", "", archive, "history save scrollback", PaletteCategory.Terminal);
        yield return new("View archived terminal text", "", view, "history read scrollback", PaletteCategory.Terminal);
        yield return new("Delete archived terminal text…", "", delete, "history remove scrollback", PaletteCategory.Terminal);
    }
}
