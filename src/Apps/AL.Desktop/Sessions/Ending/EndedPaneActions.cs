using AL.Session.Contracts;
using AL.Workspaces;

namespace AL.Desktop;

/// <summary>Resolves the current location and saved binding of an ended pane when a bar action is chosen.</summary>
internal sealed class EndedPaneActions(IOpenWindow window, PaneIdentities identities,
    Func<Guid, Guid, Task> close, Func<Guid, Guid, Pane, Task> reconnect, Func<Guid, Guid, Pane, Task> choose,
    Func<Guid, Pane, WorkspacePaneSnapshot, AgentStartMode, string?, Task> startAgent,
    Func<Guid, Guid, Task> startProfile)
{
    internal EndedPaneBar Bar(Guid pane, Pane view, SessionInfo? session, EndedPane offer,
        string? destination) => new(offer, async action =>
    {
        // The pane can have moved to another screen since the bar was made.
        var screen = window.Panes.Layouts.FirstOrDefault(pair => pair.Value.Panes.Any(leaf => leaf.PaneId == pane)).Key;
        if (window.Phases.IsClosing || screen == Guid.Empty || window.Panes.Views.GetValueOrDefault(pane) != view) return;
        window.Navigator.ActivatePane(pane);
        switch (action)
        {
            case EndedPaneAction.ClosePane:
                await close(screen, pane);
                break;
            case EndedPaneAction.Reconnect:
                await ReconnectPaneAsync(screen, pane, view);
                break;
            case EndedPaneAction.NewConversation:
                if (identities.Saved.GetValueOrDefault(pane) is { } agent)
                    await startAgent(pane, view, agent, AgentStartMode.New, null);
                break;
            default:
                if (session is not null) await StartAgainAsync(screen, pane, view, session);
                break;
        }
    }, destination);

    private Task ReconnectPaneAsync(Guid screen, Guid pane, Pane view) =>
        identities.Saved.GetValueOrDefault(pane)?.ConnectionProfileId is not null
            ? reconnect(screen, pane, view) : choose(screen, pane, view);

    private async Task StartAgainAsync(Guid screen, Guid pane, Pane view, SessionInfo ended)
    {
        if (identities.Saved.GetValueOrDefault(pane) is not { } binding) return;
        if (ended.Shell == "ssh") await ReconnectPaneAsync(screen, pane, view);
        else if (binding is { ProfileId: "generic", AgentProfileId: not null })
        {
            var conversation = await AgentRunRecords.ReadLastConversationAsync(ended.Id);
            await startAgent(pane, view, binding,
                conversation is null ? AgentStartMode.PickConversation : AgentStartMode.Resume, conversation);
        }
        else await startProfile(screen, pane);
    }
}
