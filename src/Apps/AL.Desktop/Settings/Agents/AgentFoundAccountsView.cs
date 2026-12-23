using AL.Agents;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace AL.Desktop;

/// <summary>Account folders on this computer that can be added one by one or all at once.</summary>
internal sealed class AgentFoundAccountsView : StackPanel
{
    private readonly AgentAccountsPresenter presenter;
    private readonly AgentPageControls controls;
    private readonly Button addAll;
    private readonly TextBlock nothing;
    private readonly TextBlock error;
    private readonly StackPanel rows = new() { Spacing = 4 };
    private readonly List<Button> actions = [];
    private IReadOnlyList<FoundAgentAccount> shown = [];
    private bool adding;

    /// <summary>Accounts were added. The ID is that of the first one.</summary>
    internal event Action<Guid>? Added;

    internal AgentFoundAccountsView(AgentAccountsPresenter presenter, AgentPageControls controls)
    {
        this.presenter = presenter;
        this.controls = controls;
        Name = "AgentFoundAccounts";
        Spacing = 6;
        addAll = controls.Button("Add all", "AgentFoundAddAll", () => AddAsync(shown), "Add all found accounts",
            WorkspaceIcon.Plus);
        addAll.Margin = new Thickness(12, 0, 0, 0);
        nothing = controls.Label("", controls.Muted);
        error = controls.Error("AgentFoundError");
        Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Children = { controls.Heading("Found on this computer"), addAll }
        });
        Children.Add(nothing);
        Children.Add(rows);
        Children.Add(error);
    }

    internal Button? FirstAction => actions.FirstOrDefault();

    internal void ClearError() => AgentPageControls.Show(error, null);

    /// <summary>Keeps the rows, and with them the focus, until something else is found.</summary>
    internal void Render()
    {
        IsVisible = presenter.IsLoaded && presenter.Problem is null;
        var found = presenter.Discovery.Accounts;
        if (!shown.SequenceEqual(found))
        {
            shown = found;
            actions.Clear();
            rows.Children.Clear();
            foreach (var account in found) rows.Children.Add(Row(account));
        }
        AgentPageControls.Show(nothing, found.Count > 0 ? null
            : presenter.Rows.Count > 0 ? "No other account folders." : "No account folders in your user profile. Create an account below.");
        addAll.IsVisible = found.Count > 1;
        foreach (var action in actions.Append(addAll)) action.IsEnabled = presenter.CanAct && !adding;
    }

    private Border Row(FoundAgentAccount account)
    {
        var agent = presenter.Catalog.Find(account.AdapterId)?.DisplayName ?? account.AdapterId;
        var title = $"{agent} · {account.SuggestedName}";
        var add = controls.Button("Add", "AgentFoundAdd", () => AddAsync([account]), $"Add {title}, {account.Directory}",
            WorkspaceIcon.Plus);
        add.Margin = new Thickness(8, 0, 0, 0);
        actions.Add(add);
        DockPanel.SetDock(add, Dock.Right);
        var folder = controls.Label(account.IsDefault ? $"{account.Directory} · also used outside AL" : account.Directory, controls.Muted);
        ToolTip.SetTip(folder, account.Directory);
        return new Border
        {
            Name = "AgentFound", BorderBrush = controls.Border, BorderThickness = new Thickness(1), Padding = new Thickness(10, 5),
            Child = new DockPanel
            {
                Children = { add, new StackPanel { Spacing = 1, Children = { controls.Label(title, controls.Text), folder } } }
            }
        };
    }

    // Stops at the first failure. Accounts added before it stay, and the others are still offered.
    private async Task AddAsync(IReadOnlyList<FoundAgentAccount> accounts)
    {
        if (adding) return;
        adding = true;
        ClearError();
        Guid? first = null;
        try
        {
            foreach (var account in accounts)
            {
                var outcome = await presenter.AttachAsync(account.SuggestedName, account.AdapterId, account.Directory);
                if (outcome is null) return;
                if (!outcome.Succeeded)
                {
                    AgentPageControls.Show(error, $"{account.Directory}: {outcome.Error}");
                    return;
                }
                first ??= outcome.ProfileId;
            }
        }
        finally
        {
            adding = false;
            Render();
            if (first is { } id) Added?.Invoke(id);
        }
    }
}
