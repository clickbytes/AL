using AL.Memory;

namespace AL.Desktop;

/// <summary>Return to the recorded project and exact conversation or pane while the original scope is valid.</summary>
internal sealed class AssistantOrigins(AssistantService service, IWindowLife life, INotices notices,
    IOpenWindows windows, WorkspaceStores stores, AgentHistoryPanel history, WorkspaceToolHost pages,
    Action leavePopup)
{
    internal async Task ShowAgentAsync(Guid project, Guid run, Guid account, int scope)
    {
        if (!Current(scope)) return;
        leavePopup();
        await history.OpenAsync(project);
        if (Current(scope) && pages.Current == AgentHistoryPanel.Name && !history.View.FocusRecord(run, account))
            notices.Refuse("The original run is no longer listed in this project.");
    }

    internal async Task ShowPaneAsync(ActivityItem item, int scope)
    {
        if (!Current(scope)) return;
        var membership = await Task.Run(() => stores.Projects().Load().Membership);
        if (!Current(scope)) return;
        foreach (var window in windows.All)
        {
            if (window.Parts.Tools.AssistantPanes.Find(item, membership) is not { } pane) continue;
            leavePopup();
            window.Navigator.BringForward();
            await window.Parts.Sessions.Navigation.SelectAsync(new(window, pane.Screen, pane.Pane, "", "", false, 0));
            return;
        }
        notices.Refuse("The original pane is no longer available. No session was started.");
    }

    private bool Current(int revision) => !life.Ending && revision == service.Revision;
}
