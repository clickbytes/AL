using AL.Desktop;

[Flags]
internal enum TourState { Empty = 1, Live = 2, Connected = 4 }

/// <summary>One picture: the states it exists in and the step that opens it in a new window.</summary>
internal sealed record TourView(string Group, string Name, TourState States, Action<TourStage> Show);

/// <summary>The views of the tour. An issue that removes or renames a view changes its line here.</summary>
internal static class TourViewList
{
    private const TourState All = TourState.Empty | TourState.Live | TourState.Connected;
    private const TourState Screens = TourState.Live | TourState.Connected;
    private const TourState Host = TourState.Connected;

    internal static IReadOnlyList<TourView> Views { get; } = Build().ToArray();

    private static IEnumerable<TourView> Build()
    {
        yield return new("start", "window", All, _ => { });
        foreach (var page in new[] { "Home", "Sessions", "Agent history", "Resources", "Connections", "Settings" })
            yield return new("tool", Slug(page), All, stage => stage.Tool(page));
        foreach (var page in new[] { "appearance", "terminal", "sessions", "keyboard", "agents" })
            yield return new("settings", page, All, stage => stage.Settings(page));

        yield return new("palette", "open", All, stage => stage.Palette());
        foreach (var query in new[] { "split", "close", "session", "new" })
            yield return new("palette", "query-" + query, All, stage => stage.Palette(query));
        yield return new("palette", "end", All, stage => stage.PaletteEnd());
        yield return new("console", "open", All, stage => stage.Console());
        yield return new("explorer", "open", All, stage => stage.Explorer());
        yield return new("explorer", "all-terminals", Screens, stage => stage.AllTerminals());
        yield return new("details", "open", All, stage => stage.Details());
        yield return new("find", "open", Screens, stage => stage.Find());

        yield return new("menu", "new-tab", All, stage => stage.ButtonMenu("NewTabOptions"));
        yield return new("tab", "menu-session", Screens, stage => stage.TabMenu("FullSessionTab_"));
        // The screen row appears only with more than one screen.
        yield return new("tab", "menu-screen", TourState.Live, stage => stage.TabMenu("WorkspaceTab_"));
        yield return new("pane", "menu", Host, stage => stage.PaneMenu());
        yield return new("pane", "actions", Host, stage => stage.PaneActions());

        yield return new("pane", "split-menu", Host, stage => stage.SplitButtonMenu());
        yield return new("pane", "ended", Host, stage => stage.EndedPane("pwsh", 3));
        yield return new("pane", "ssh-lost", Host, stage => stage.EndedPane("ssh", 255));
        yield return new("pane-window", "two-panes", Host, stage => stage.PaneWindow());
        yield return new("menu", "start-agent", Host, stage => stage.StartAgentMenu());
        yield return new("sessions", "saved-layouts", Host, stage => stage.SavedLayouts());
        yield return new("sessions", "after-restart", Screens, stage => stage.AfterRestart());
        yield return new("settings", "keyboard-recording", All, stage => stage.RecordShortcut());

        yield return new("notice", "information", All, stage => stage.Notice(NoticeSeverity.Information,
            "No kept text for this session."));
        yield return new("notice", "success", All, stage => stage.Notice(NoticeSeverity.Success,
            "Terminal text kept for 24 hours."));
        yield return new("notice", "warning", All, stage => stage.Notice(NoticeSeverity.Warning,
            "The saved terminal belongs to another host."));
        yield return new("notice", "failure", All, stage => stage.Notice(NoticeSeverity.Failure,
            "Could not remove the kept text.", new NoticeAction("Try again", () => Task.CompletedTask)));
        yield return new("notice", "history", All, stage => stage.NoticeHistory());

        yield return new("dialog", "theme", All, stage => stage.Dialog("Theme for this window…", "Theme for this window"));
        foreach (var (name, command, title, states) in new (string, string, string, TourState)[]
                 {
                     ("new-session", "New session…", "New session", All),
                     ("rename-session", "Rename session…", "Rename session", All),
                     ("rename-screen", "Rename screen…", "Rename screen", Screens),
                     ("rename-pane", "Rename pane…", "Rename pane", Screens),
                     ("new-project", "New project…", "New project", All),
                     ("rename-project", "Rename project…", "Rename project", Host),
                     ("move-to-project", "Move session to project…", "Move session to project", Host),
                     ("project-cpu", "CPU limit for this project…", "Default CPU limit per terminal", Host),
                     ("discover-tools", "Find installed command-line tools…", "Discover command-line tools", Host),
                     ("end-terminal", "End terminal…", "End terminal?", Host),
                     ("close-pane", "Close pane", "Close pane?", Host),
                     ("projects-budgets", "Projects & budgets…", "Projects & budgets", All),
                     ("recovery-settings", "Folder and tool after a restart…", "Folder and tool after a restart", All),
                     ("archive-text", "Keep the terminal text…", "Keep the terminal text?", Host),
                     ("delete-archive", "Delete the kept text…", "Delete the kept text?", All)
                 })
            yield return new("dialog", name, states, stage => stage.Dialog(command, title));

        yield return new("dialog", "limit-group", Host, stage => stage.DomainLimits());
        yield return new("dialog", "add-connection", All, stage => stage.AddConnection());
        yield return new("dialog", "view-archive", All, stage => stage.ViewArchive());
        yield return new("dialog", "review-saved-tool", Host, stage => stage.ReviewSavedTool());
        // Not drawn, because the fixtures cannot open them without the computer of the person: the folder picker of
        // "Set project folder…" is a window of Windows, and an extension dialog needs an installed extension.

        // 740 is the narrowest window that the product allows. The start picture is the widest.
        foreach (var width in new[] { 900, 740 })
            yield return new("width", width.ToString(System.Globalization.CultureInfo.InvariantCulture), All,
                stage => stage.Width(width));
    }

    private static string Slug(string page) => page.ToLowerInvariant().Replace(' ', '-');
}
