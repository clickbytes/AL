using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace AL.Desktop;

/// <summary>The Agent accounts page: it shows the presenter state and keeps the focus in a sensible place.</summary>
internal sealed class AgentAccountsView : StackPanel
{
    private readonly AgentAccountsPresenter presenter;
    private readonly AgentPageControls controls;
    private readonly Button attach;
    private readonly Button create;
    private readonly Button reload;
    private readonly AgentAccountFormView form;
    private readonly TextBlock problem;
    private readonly TextBlock empty;
    private readonly StackPanel list = new() { Name = "AgentAccountList", Spacing = 6 };
    private readonly Dictionary<Guid, AgentAccountRowView> rows = [];

    internal AgentDialogs Dialogs { get; set; } = AgentDialogs.Unavailable;
    internal event Action? ProfilesChanged;

    internal AgentAccountsView(AgentAccountsPresenter presenter, IBrush text, IBrush muted, IBrush accent, IBrush border)
    {
        this.presenter = presenter;
        controls = new(text, muted, accent, border);
        Name = "SettingsAgentAccounts";
        Spacing = 8;
        attach = controls.Button("Attach folder…", "AgentAttach", () => Open(AgentFormMode.Attach), "Attach existing folder");
        create = controls.Button("New account folder…", "AgentNew", () => Open(AgentFormMode.Create));
        reload = controls.Button("Reload", "AgentReload", ReloadAsync, "Reload agent accounts");
        form = new(presenter, controls) { Dialogs = () => Dialogs };
        form.Added += id => FocusLater(() => FocusRow(id));
        form.Cancelled += () => FocusLater(() => (form.Mode == AgentFormMode.Create ? create : attach).Focus());
        problem = controls.Error("AgentAccountProblem");
        empty = controls.Label("", muted);
        Children.Add(new WrapPanel { Orientation = Orientation.Horizontal, LineSpacing = 4, Children = { attach, create, reload } });
        Children.Add(problem);
        Children.Add(form);
        Children.Add(empty);
        Children.Add(list);
        presenter.Changed += Render;
        presenter.ProfilesChanged += () => ProfilesChanged?.Invoke();
        Render();
    }

    /// <summary>The control that search and the palette focus.</summary>
    internal Control FirstAction => attach;

    internal void Reload() => _ = UiCommand.RunAsync(ReloadAsync, "Load agent accounts");

    /// <summary>Closes the open form or name editor. False when there is none.</summary>
    internal bool TryCancelEdit()
    {
        if (rows.Values.FirstOrDefault(row => row.IsRenaming) is { } renaming) renaming.CancelRename();
        else if (form.IsVisible) form.Cancel();
        else return false;
        return true;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Reload();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        presenter.Close();
        base.OnDetachedFromVisualTree(e);
    }

    // Earlier failures no longer describe what the reloaded page shows.
    private Task ReloadAsync()
    {
        form.ClearError();
        foreach (var row in rows.Values) row.ClearError();
        return presenter.LoadAsync();
    }

    private Task Open(AgentFormMode mode)
    {
        form.Open(mode);
        return Task.CompletedTask;
    }

    private void Render()
    {
        AgentPageControls.Show(problem, presenter.Problem);
        attach.IsEnabled = create.IsEnabled = presenter.CanAct;
        form.SetEnabled(presenter.CanAct);
        AgentPageControls.Show(empty, !presenter.IsLoaded ? "Loading…"
            : presenter.Problem is null && presenter.Rows.Count == 0 ? "No agent accounts yet." : null);
        foreach (var id in rows.Keys.Except(presenter.Rows.Select(row => row.Profile.Id)).ToArray())
        {
            list.Children.Remove(rows[id]);
            rows.Remove(id);
        }
        for (var index = 0; index < presenter.Rows.Count; index++)
        {
            var row = presenter.Rows[index];
            if (rows.TryGetValue(row.Profile.Id, out var view)) view.Update(row);
            else rows.Add(row.Profile.Id, view = CreateRow(row));
            var current = list.Children.IndexOf(view);
            if (current < 0) list.Children.Insert(index, view);
            else if (current != index) list.Children.Move(current, index);
        }
    }

    private AgentAccountRowView CreateRow(AgentAccountRow row)
    {
        var view = new AgentAccountRowView(presenter, controls, row) { Dialogs = () => Dialogs };
        view.Position = () => list.Children.IndexOf(view);
        view.Detached += position => FocusLater(() =>
        {
            if (list.Children.Count == 0) attach.Focus();
            else ((AgentAccountRowView)list.Children[Math.Clamp(position, 0, list.Children.Count - 1)]).FocusActions();
        });
        return view;
    }

    private void FocusRow(Guid id)
    {
        if (rows.TryGetValue(id, out var row)) row.FocusActions();
    }

    // Rows that were just added cannot take the focus before they are measured.
    private static void FocusLater(Action focus) => Dispatcher.UIThread.Post(focus, DispatcherPriority.Loaded);
}
