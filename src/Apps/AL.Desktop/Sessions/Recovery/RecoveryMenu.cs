using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Controls;

namespace AL.Desktop;

internal sealed class RecoveryMenu(RecoveredObserver observer, RecoverySsh ssh, EndedPaneActions endings,
    ScreenRecovery screen, RecoveredAgents agents, Func<Task> openRecovery)
{
    /// <param name="ended">The terminal of the pane has ended, so there is nothing to retry.</param>
    internal void AddRecoveryActions(Guid tab, Guid id, Pane view, WorkspacePaneSnapshot binding,
        bool ended = false)
    {
        if (view.ContextMenu is not { } menu) return;
        menu.Items.Add(new Separator());
        menu.Items.Add(RecoveryMenuItem());
        if (!ended && binding.Session is { } link)
        {
            var retry = new MenuItem { Header = "Retry connection" };
            retry.Click += async (_, _) => await observer.RetryObserverAsync(tab, id, view, link);
            menu.Items.Add(retry);
        }
        if (binding.ConnectionProfileId is not null || view.ConnectionEnded)
        {
            Task Reconnect() => ssh.ReconnectSavedSshAsync(tab, id, view);
            var reconnect = new MenuItem { Header = "Reconnect SSH profile" };
            reconnect.Click += async (_, _) => await Reconnect();
            menu.Items.Add(reconnect);
            var choose = new MenuItem { Header = "Choose connection…" };
            choose.Click += async (_, _) => await ssh.ChooseSshProfileForPaneAsync(tab, id, view);
            menu.Items.Add(choose);
            if (view.EndedText is null)
                view.ShowEnded(null, endings.Bar(id, view, null, EndedPaneRule.NotConnected, binding.ConnectionDestination));
        }
        else if (binding is not { ProfileId: "generic", AgentProfileId: not null })
        {
            var start = new MenuItem { Header = "Start saved profile" };
            start.Click += async (_, _) => await screen.StartSingleSavedProfileAsync(tab, id);
            menu.Items.Add(start);
        }
        if (binding.AgentProfileId is not null)
        {
            var choose = new MenuItem { Header = "Choose a conversation" };
            choose.Click += async (_, _) => await agents.StartPaneAgentAsync(id, view, binding, AgentStartMode.PickConversation);
            menu.Items.Add(choose);
            var fresh = new MenuItem { Header = "New conversation" };
            fresh.Click += async (_, _) => await agents.StartPaneAgentAsync(id, view, binding, AgentStartMode.New);
            menu.Items.Add(fresh);
        }
        var recoverScreen = new MenuItem { Header = ScreenRecovery.RecoverScreenCommand };
        recoverScreen.Click += async (_, _) => await screen.RecoverScreenAsync(tab);
        menu.Opened += (_, _) => recoverScreen.IsVisible = binding.ConnectionProfileId is null && screen.CanRecoverScreen(tab);
        menu.Items.Add(recoverScreen);
    }

    private MenuItem RecoveryMenuItem()
    {
        var item = new MenuItem { Header = "After a restart…" };
        item.Click += async (_, _) => await openRecovery();
        return item;
    }
}
