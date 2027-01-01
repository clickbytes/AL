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
        AgentTabs = owner.Own(new AgentTabStatus(window.Services.AgentStates, window.Windows, life, window.Redraw));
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

    internal AgentStartWindow AgentStart(AgentPlace? place = null, Action<string>? progress = null) =>
        new(host, active, life, notices, workspace, agentScreens, place, progress);
}
