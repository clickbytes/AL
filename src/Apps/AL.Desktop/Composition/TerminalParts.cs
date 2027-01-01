namespace AL.Desktop;

/// <summary>What starts terminals and measures them: launches, agents, resources and limits.</summary>
internal sealed class TerminalParts
{
    private readonly SessionController host;
    private readonly IActivePane active;
    private readonly IWindowLife life;
    private readonly INotices notices;
    private readonly Guid workspace;
    private readonly AgentLaunchScreens agentScreens;

    internal TerminalParts(WindowContext window, PartOwner owner)
    {
        Cpu = owner.Own(new TabCpuMonitor(window.Windows, window.Life));
        host = window.Host;
        active = window.Active;
        life = window.Life;
        notices = window.Notices;
        workspace = window.Workspace.Id;
        agentScreens = new(window.Opener, window.Navigator, window.Services.SessionProfiles, window.Defaults);
        var dialogs = window.Dialogs;
        var brushes = window.Brushes;
        Launch = new(host, window.Settings, window.Defaults, life, active, window.Opener, notices,
            () => new(dialogs, brushes, WorkspaceButtonStyle.CreateAction));
        Ssh = new(host, window.Phases, life, notices, window.Opener, window.Defaults, window.Identities, window.Panes);
        Reconnect = new(host, window.Phases, life, window.Panes, window.Defaults, window.Activity, notices,
            new(window.Panes, window.Identities, window.Navigator, active, life, window.Layout));
        AgentTabs = owner.Own(new AgentTabStatus(window.Services.AgentStates, window.Windows, life, window.Redraw));
        var pages = window.Pages;
        var assistant = window.Services.Assistant;
        History = owner.Own(new AgentHistoryPanel(life, pages, window.Services.AgentStates,
            new(host, window.Windows, life,
                (title, text, action, kind) => dialogs.ConfirmAsync(title, text, action, kind),
                runs => AL.Agents.AgentRunStore.OpenDefault().Delete(runs), assistant.ForgetRunsAsync)));
        var stores = window.Services.Stores;
        Folders = owner.Own(new TerminalFolderTracking(host, window.Panes, life, window.Phases,
            () => pages.IsVisible, new((link, path) => TerminalFolders.Save(stores.Folders(), link, path))));
        var place = window.Place;
        Bells = new(window.Screens, window.Panes, life, window.Redraw, () =>
        {
            var shown = place.ShownWindow;
            if (!shown.IsActive) TaskbarFlash.Flash(shown);
        }, BellSound.Play);
    }

    internal TabCpuMonitor Cpu { get; }
    internal ScreenBells Bells { get; }
    internal AgentTabStatus AgentTabs { get; }
    internal TerminalFolderTracking Folders { get; }
    internal TerminalLaunch Launch { get; }
    internal AgentHistoryPanel History { get; }
    internal SshProfileLaunch Ssh { get; }
    internal SshPaneReconnect Reconnect { get; }

    internal AgentStartWindow AgentStart(AgentPlace? place = null, Action<string>? progress = null) =>
        new(host, active, life, notices, workspace, agentScreens, place, progress);
}
