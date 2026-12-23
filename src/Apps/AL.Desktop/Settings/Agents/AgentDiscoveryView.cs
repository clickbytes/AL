using AL.Agents;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;

namespace AL.Desktop;

/// <summary>Accounts that can be added with one press, and where each agent CLI is installed.</summary>
internal sealed class AgentDiscoveryView : StackPanel
{
    private readonly AgentAccountsPresenter presenter;
    private readonly AgentPageControls controls;
    private readonly List<Button> actions = [];
    private AgentDiscovery shown = AgentDiscovery.Nothing;

    internal event Action<Guid>? Added;

    internal AgentDiscoveryView(AgentAccountsPresenter presenter, AgentPageControls controls)
    {
        this.presenter = presenter;
        this.controls = controls;
        Name = "AgentDiscovery";
        Spacing = 6;
    }

    /// <summary>Keeps the rows, and with them the focus, until something else is found.</summary>
    internal void Render()
    {
        if (!ReferenceEquals(shown, presenter.Discovery))
        {
            shown = presenter.Discovery;
            Children.Clear();
            actions.Clear();
            if (shown.Accounts.Count > 0) Children.Add(Heading("Found on this computer"));
            foreach (var account in shown.Accounts) Children.Add(AccountRow(account));
            if (shown.Installations.Count > 0) Children.Add(Heading("Installed agents"));
            foreach (var installation in shown.Installations) Children.Add(InstallationRow(installation));
        }
        foreach (var action in actions) action.IsEnabled = presenter.CanAct;
    }

    private TextBlock Heading(string text)
    {
        var heading = controls.Label(text, controls.Text);
        heading.FontWeight = Avalonia.Media.FontWeight.SemiBold;
        heading.Margin = new Thickness(0, 6, 0, 0);
        return heading;
    }

    private Border AccountRow(FoundAgentAccount account)
    {
        var agent = presenter.Catalog.Find(account.AdapterId)?.DisplayName ?? account.AdapterId;
        var title = $"{agent} · {account.SuggestedName}";
        var error = controls.Error("AgentFoundError");
        var add = controls.Button("Add", "AgentFoundAdd", async () =>
        {
            AgentPageControls.Show(error, null);
            var outcome = await presenter.AttachAsync(account.SuggestedName, account.AdapterId, account.Directory);
            if (outcome is null) return;
            if (outcome.Succeeded) Added?.Invoke(outcome.ProfileId);
            else AgentPageControls.Show(error, outcome.Error);
        }, $"Add {title}, {account.Directory}");
        actions.Add(add);
        var folder = controls.Label(account.Directory, controls.Muted);
        ToolTip.SetTip(folder, account.Directory);
        var text = new StackPanel { Spacing = 2, Children = { controls.Label(title, controls.Text), folder } };
        if (account.IsDefault) text.Children.Add(controls.Label($"{agent} also uses this folder outside AL.", controls.Muted));
        text.Children.Add(error);
        DockPanel.SetDock(add, Dock.Right);
        add.Margin = new Thickness(8, 0, 0, 0);
        return new Border
        {
            Name = "AgentFound", BorderBrush = controls.Border, BorderThickness = new Thickness(1), Padding = new Thickness(10, 8),
            Child = new DockPanel { Children = { add, text } }
        };
    }

    private TextBlock InstallationRow(AgentInstallation installation)
    {
        var row = controls.Label(installation.Executable is { } path ? $"{installation.AgentName} · {path}"
            : $"{installation.AgentName} · Not found on PATH. Install it, restart AL and open this page again.", controls.Muted);
        row.Name = "AgentInstallation_" + installation.AdapterId;
        AutomationProperties.SetName(row, row.Text);
        return row;
    }
}
