using AL.Memory;
using Avalonia.Controls;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private AssistantPanel? assistant;

    private Control BuildAssistantPage()
    {
        var sources = new AssistantSources(Services.Assistant, Dialogs, Notices, Seen, ShowSourceAgentAsync,
            ShowSourcePaneAsync, AssistantHandoffAsync);
        var actions = new AskPanelActions(mark => AskLauncher.Update(statusBar.Ask, mark), AssistantFinished,
            ConfigureAssistantAsync, FloatAssistant,
            () => DismissQuickAsk(), OpenAssistantDockAsync, UpdateAskInputTarget);
        assistant = new AssistantPanel(Seen, actions, sources, Services.Assistant, Services.Accounts,
            new AssistantLook(Text, Muted, Accent, ThemeBorder, ThemeAlert));
        Opened += (_, _) =>
        {
            Services.Assistant.Register(this, CaptureAssistantPanes);
            assistant.Connect();
        };
        Closed += (_, _) =>
        {
            assistant.Disconnect();
            Services.Assistant.Release(this);
        };
        return assistant;
    }

    internal Task ConfigureAssistantAsync() => ShowAssistantSettingsAsync(voiceFirst: false);

    private async Task ShowAssistantSettingsAsync(bool voiceFirst)
    {
        var projects = await Task.Run(() => Services.Stores.Projects().Load());
        if (closing || Dialogs.IsOpen) return;
        await new AssistantSettings(Dialogs, Services.Assistant, Services.Accounts, Services.Voice, projects, voiceFirst).ShowAsync();
    }

    private IEnumerable<PaneObservation> CaptureAssistantPanes()
    {
        if (closing || Phases.IsRestoringLayout) yield break;
        foreach (var (screen, layout) in layouts)
        foreach (var leaf in layout.Panes)
        {
            var owner = panes.GetValueOrDefault(leaf.PaneId)?.Controller;
            var session = owner?.Current ?? controller.Sessions.FirstOrDefault(x => x.Id == leaf.SessionId);
            if (session is null || session.Exited || !(owner ?? controller).Connected) continue;
            yield return new(Workspace.Id, screen, leaf.PaneId, (owner ?? controller).Generation, session,
                Services.SessionProfiles.Find(session.Id), Services.AgentStates.Find(session.Id));
        }
    }

    private async Task ShowSourceAgentAsync(Guid project, Guid run, Guid account, int scope)
    {
        if (QuickAskVisible) DismissQuickAsk(restoreFocus: false);
        await OpenAgentHistoryAsync(project);
        if (!closing && scope == Services.Assistant.Revision && tools.Current == AgentHistoryPage &&
            !agentHistory.FocusRecord(run, account)) Refuse("The original run is no longer listed in this project.");
    }

    private async Task ShowSourcePaneAsync(ActivityItem item, int scope)
    {
        var membership = await Task.Run(() => Services.Stores.Projects().Load().Membership);
        if (scope != Services.Assistant.Revision || closing) return;
        foreach (var window in OpenSessionWindows())
        foreach (var pane in window.CaptureAssistantPanes())
        {
            if (!AssistantEvidence.Matches(item, pane, membership) || window.tabs.FindView(pane.Screen) is null) continue;
            if (QuickAskVisible) DismissQuickAsk(restoreFocus: false);
            window.BringForward();
            await window.SelectOverviewNodeAsync(new(window.Seen, pane.Screen, pane.Pane, "", "", false, 0));
            return;
        }
        Refuse("The original pane is no longer available. No session was started.");
    }

    internal Task<bool> ReviewAssistantTextAsync(string title, string text, string? action) =>
        AssistantReview.ShowAsync(Dialogs, title, text, action);

    internal Task AssistantHandoffAsync(string text, int revision) =>
        SendToAsync(new Handoff(text, StillAllowed: () => Services.Assistant.Revision == revision));
}
