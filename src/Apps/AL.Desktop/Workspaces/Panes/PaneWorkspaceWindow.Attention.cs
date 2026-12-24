using Avalonia.Controls;
using Avalonia.Input;

namespace AL.Desktop;

internal sealed partial class PaneWorkspaceWindow : IAgentWindow
{
    Guid? IAgentWindow.ViewedSession =>
        IsActive && WindowState != WindowState.Minimized && !closing && !AlDialogHost.For(this).IsOpen
            ? ActiveSession : null;

    bool IAgentWindow.FlashesForAgents => inputPreferences.FlashOnAgentAttention != false;

    private Guid? ActiveSession => panes.GetValueOrDefault(layout.ActivePaneId)?.Controller.Current?.Id;

    public bool Shows(Guid session) => !closing && panes.Values.Any(pane => pane.Controller.Current?.Id == session);

    internal void ShowSession(Guid session)
    {
        if (closing || panes.FirstOrDefault(pane => pane.Value.Controller.Current?.Id == session) is not { Value: { } view } found)
            return;
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Activate(found.Key);
        view.FocusTerminal();
    }

    private bool TryNextWaitingShortcut(KeyEventArgs e)
    {
        if (!WorkspaceShortcuts.TryPaneAction(ShortcutSelection.From(inputPreferences), e.Key, e.KeyModifiers, out var index) ||
            ShortcutSelection.Actions[index].Id != WorkspaceActionIds.AgentNextWaiting) return false;
        if (WaitingAgentCycle.Next(AgentStates.Shared.Waiting(), ActiveSession) is not { } session)
            Notify("No agent is waiting for you.", NoticeSeverity.Information);
        else if (Shows(session)) ShowSession(session);
        else if (AgentWindows.Open().OfType<TerminalWindow>().FirstOrDefault() is { } main)
            _ = UiCommand.RunAsync(() => main.GoToNextWaitingAgentAsync(ActiveSession), "Go to a waiting agent");
        else Notify("The waiting agent is in no window.", NoticeSeverity.Warning);
        return true;
    }
}
