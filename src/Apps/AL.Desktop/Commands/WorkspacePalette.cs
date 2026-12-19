namespace AL.Desktop;

internal static class WorkspacePalette
{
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
        yield return new("Save layout", "", save);
        yield return new("Session recovery…", "", recover, "restore host history");
        yield return new("Session recovery settings…", "", settings, "folder restart resume");
    }

    internal static IEnumerable<WorkspaceCommand> Archives(Func<Task>? archive, Func<Task> view, Func<Task> delete)
    {
        if (archive is not null)
            yield return new("Archive terminal text…", "", archive, "history save scrollback");
        yield return new("View archived terminal text", "", view, "history read scrollback");
        yield return new("Delete archived terminal text…", "", delete, "history remove scrollback");
    }
}
