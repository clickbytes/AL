using AL.Session.Contracts;
using AL.Workspaces;

namespace AL.Desktop;

internal sealed class SavedPaneStarts(IOpenWindow window, RestoredPaneStart panes, LaunchDefaults defaults,
    AgentSessionProfiles profiles, ScreenProfileRecovery profileRecovery, SessionReport report,
    Func<SessionController> newController, TerminalLaunch launch, INotices notices)
{
    internal Task<WorkspaceLayout?> StartRestoredMainProfileAsync(Guid tabId, Guid paneId, Func<bool>? stillConfirmed = null, string folder = "",
        Action<string>? refused = null) =>
        panes.StartInRestoredPaneAsync(tabId, paneId, (saved, generation, current) =>
            SavedProfileLauncher.StartAsync(saved, folder, defaults.Domain, generation, profiles,
                () => current() && stillConfirmed?.Invoke() != false, profileRecovery, message =>
                {
                    notices.Post(message, NoticeSeverity.Warning);
                    refused?.Invoke(message);
                }, report, newController, starter: launch.Shells));

    /// <summary>Starts the agent in the empty saved pane. Null when the pane does not show it.</summary>
    internal async Task<SessionInfo?> StartAgentInPaneAsync(Guid paneId, Guid account,
        Func<SessionController, Task<SessionInfo?>> create)
    {
        SessionInfo? started = null;
        string? refusal = null;
        var tab = window.Panes.Layouts.FirstOrDefault(item => item.Value.Panes.Any(leaf => leaf.PaneId == paneId)).Key;
        var shown = await panes.StartInRestoredPaneAsync(tab, paneId, async (saved, generation, current) =>
        {
            started = await PaneAgentLauncher.StartAsync(account, generation, profiles,
                () => current() && saved.AgentProfileId == account, create, message => refusal = message,
                report);
            return started is null ? null : new WorkspaceSessionLink(generation, started.Id);
        });
        if (shown is not null) return started;
        if (!window.Phases.IsClosing)
            notices.Post(started is null ? refusal ?? "The saved pane changed. Nothing was started."
                : "The agent started, but this pane could not show it. Open it from Explorer.", NoticeSeverity.Warning);
        return null;
    }
}
