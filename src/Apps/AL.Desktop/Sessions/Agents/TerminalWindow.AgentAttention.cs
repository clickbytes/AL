using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;

namespace AL.Desktop;

// Leads the user to the agents that wait for them.
internal sealed partial class TerminalWindow : IAgentWindow
{
    private const string NextWaitingTitle = "Go to the next waiting agent";

    private readonly Button waitingAgents = ActionButton("", WorkspaceButtonVariant.Ghost);
    private readonly TextBlock waitingCount = new() { VerticalAlignment = VerticalAlignment.Center };

    Guid? IAgentWindow.ViewedSession =>
        IsActive && IsVisible && WindowState != WindowState.Minimized && !closing && !tools.IsVisible &&
        !AlDialogHost.For(this).IsOpen ? ActiveController.Current?.Id : null;

    bool IAgentWindow.FlashesForAgents => settings.Current.FlashOnAgentAttention != false;

    bool IAgentWindow.Shows(Guid session) => !closing && (controller.Current?.Id == session ||
        tabs.Views.Any(tab => ScreenTerminals(tab).Contains(session)));

    /// <summary>The count of waiting agents in the status bar. Hidden while nothing waits.</summary>
    private Button BuildWaitingAgents()
    {
        WorkspaceStyle.Compact(waitingAgents);
        waitingAgents.Name = "WaitingAgents";
        AutomationProperties.SetLiveSetting(waitingAgents, AutomationLiveSetting.Polite);
        waitingAgents.Height = WorkspaceStyle.BarHeight;
        waitingAgents.SetValue(TextElement.ForegroundProperty, agentBrushes.For(AgentDisplayState.Waiting));
        waitingAgents.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 4,
            Children = { WorkspaceStyle.Icon(WorkspaceIcon.AgentWaiting), waitingCount }
        };
        waitingAgents.Click += async (_, _) => await GoToNextWaitingAgentAsync(ActiveController.Current?.Id);
        ShowWaitingAgents();
        return waitingAgents;
    }

    private void ShowWaitingAgents()
    {
        var waiting = AgentStates.Shared.Waiting();
        var count = waiting.Count;
        waitingAgents.IsVisible = count > 0;
        if (count == 0) return;
        waitingCount.Text = $"{count} waiting";
        var shortcut = bindings.Text(WorkspaceActionIds.AgentNextWaiting) is { Length: > 0 } chord ? $" · {chord}" : "";
        var reasons = waiting.Select(id => AgentStates.Shared.Find(id)?.Text).OfType<string>()
            .GroupBy(text => text).Select(group => group.Count() > 1 ? $"{group.Key} ×{group.Count()}" : group.Key);
        var detail = " " + string.Join(" · ", reasons) + ".";
        var hint = $"{count} {(count == 1 ? "agent waits" : "agents wait")} for you.{detail} {NextWaitingTitle}{shortcut}";
        if (AutomationProperties.GetName(waitingAgents) == hint) return;
        AutomationProperties.SetName(waitingAgents, hint);
        ToolTip.SetTip(waitingAgents, hint);
    }

    private WorkspaceCommand NextWaitingAgentCommand() => new(NextWaitingTitle, "",
        () => GoToNextWaitingAgentAsync(ActiveController.Current?.Id), "agent waiting attention permission question",
        PaletteCategory.Terminal, Id: WorkspaceActionIds.AgentNextWaiting);

    /// <param name="current">The terminal the user is in, so that repeating the command moves on.</param>
    internal async Task GoToNextWaitingAgentAsync(Guid? current)
    {
        if (!CommandsAvailable) return;
        if (WaitingAgentCycle.Next(AgentStates.Shared.Waiting(), current) is not { } session)
        {
            Notify("No agent is waiting for you.", NoticeSeverity.Information);
            return;
        }
        if (FindSessionView(session) is not null)
        {
            await GoToSessionAsync(session);
            return;
        }
        if (AgentWindows.Open().OfType<PaneWorkspaceWindow>().FirstOrDefault(window => window.Shows(session)) is { } other)
        {
            other.ShowSession(session);
            return;
        }
        BringForward();
        // No window shows this terminal, so this one attaches it.
        await SelectAsync(session);
    }
}
