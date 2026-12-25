using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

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
    private readonly AgentFoundAccountsView found;
    private readonly AgentInstallationsView installations;
    private readonly TextBlock problem;
    private readonly TextBlock empty;
    private readonly TextBlock approval;
    private readonly StackPanel list = new() { Name = "AgentAccountList", Spacing = 6 };
    private readonly Dictionary<Guid, AgentAccountRowView> rows = [];
    private Visual[] watched = [];

    internal AgentDialogs Dialogs { get; set; } = AgentDialogs.Unavailable;
    internal event Action? ProfilesChanged;

    internal AgentAccountsView(AgentAccountsPresenter presenter, IBrush text, IBrush muted, IBrush accent, IBrush border)
    {
        this.presenter = presenter;
        controls = new(text, muted, accent, border);
        Name = "SettingsAgentAccounts";
        Spacing = 14;
        create = controls.Button("New account…", "AgentNew", () => Open(AgentFormMode.Create), icon: WorkspaceIcon.Plus);
        attach = controls.Button("Use another folder…", "AgentAttach", () => Open(AgentFormMode.Attach),
            icon: WorkspaceIcon.FolderOpen);
        reload = controls.Button("Reload", "AgentReload", ReloadAsync, "Reload agent accounts", WorkspaceIcon.Refresh);
        form = new(presenter, controls) { Dialogs = () => Dialogs };
        form.Added += id => FocusAfter(form, () => FocusRow(id));
        form.Cancelled += () => FocusLater(() => (form.Mode == AgentFormMode.Create ? create : attach).Focus());
        found = new(presenter, controls);
        found.Added += id => FocusAfter(found, () => FocusRow(id));
        installations = new(presenter, controls);
        problem = controls.Error("AgentAccountProblem");
        empty = controls.Label("", muted);
        approval = controls.Label("AL runs an agent program only after you approve that exact file. You approve it once. " +
            "AL asks again when the file changes.", muted);
        approval.Name = "AgentApprovalExplanation";
        reload.Margin = new Thickness(12, 0, 0, 0);
        // In the order of use: what is there, what can be added at once, and only then what must be typed.
        Children.Add(Section(new StackPanel
        {
            Orientation = Orientation.Horizontal, Children = { controls.Heading("Your accounts"), reload }
        }, problem, empty, approval, list));
        Children.Add(found);
        Children.Add(Section(controls.Heading("Add another account"),
            new WrapPanel { Orientation = Orientation.Horizontal, LineSpacing = 4, Children = { create, attach } },
            Readable(form)));
        Children.Add(installations);
        presenter.Changed += Render;
        presenter.ProfilesChanged += () => ProfilesChanged?.Invoke();
        Render();
    }

    /// <summary>The control that search and the palette focus.</summary>
    internal Control FirstAction => found.FirstAction ?? create;

    /// <summary>Warnings and errors follow the theme of the window.</summary>
    internal void FollowAlertColors(SolidColorBrush warning, SolidColorBrush danger) =>
        controls.FollowAlertColors(warning, danger);

    internal void Reload() => _ = UiCommand.RunAsync(ReloadAsync, "Load agent accounts");

    /// <summary>No sign-in check of this page runs or waits.</summary>
    internal bool ChecksIdle => presenter.SignIns.Idle;

    /// <summary>Follows a change of the accounts that was made elsewhere.</summary>
    internal void RefreshAccounts() => _ = UiCommand.RunAsync(presenter.RefreshAsync, "Load agent accounts");

    internal void ProgramApproved(string adapterId) => presenter.CheckApproved(adapterId);

    /// <summary>Opens the form for a new account, after the page has been laid out.</summary>
    internal void NewAccount() => FocusLater(() => form.Open(AgentFormMode.Create));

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
        // Settings keeps the page attached and hides its section when another category is shown.
        watched = [this, .. this.GetVisualAncestors()];
        foreach (var visual in watched) visual.PropertyChanged += OnVisibilityChanged;
        // The checks can be shared and outlive this page.
        presenter.SignIns.Changed += ShowSignIn;
        presenter.Shown = watched.All(visual => visual.IsVisible);
        Reload();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        foreach (var visual in watched) visual.PropertyChanged -= OnVisibilityChanged;
        watched = [];
        presenter.SignIns.Changed -= ShowSignIn;
        presenter.Close();
        base.OnDetachedFromVisualTree(e);
    }

    private void ShowSignIn(Guid id)
    {
        if (rows.TryGetValue(id, out var row)) row.ShowSignIn();
        ShowExplanation();
    }

    private void OnVisibilityChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != IsVisibleProperty) return;
        var shown = watched.All(visual => visual.IsVisible);
        if (shown == presenter.Shown) return;
        presenter.Shown = shown;
        if (shown) Reload();
    }

    // Earlier failures no longer describe what the reloaded page shows.
    private Task ReloadAsync()
    {
        form.ClearError();
        found.ClearError();
        foreach (var row in rows.Values) row.ClearError();
        return presenter.LoadAsync();
    }

    // A form over the whole width of a large window is hard to read.
    private static Grid Readable(Control content) => new()
    {
        ColumnDefinitions = { new ColumnDefinition(GridLength.Star) { MaxWidth = 420 } }, Children = { content }
    };

    private static StackPanel Section(params Control[] content)
    {
        var section = new StackPanel { Spacing = 6 };
        section.Children.AddRange(content);
        return section;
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
        found.Render();
        installations.Render();
        AgentPageControls.Show(empty, !presenter.IsLoaded ? "Loading…"
            : presenter.Problem is null && presenter.Rows.Count == 0 ? "No agent accounts yet." : null);
        // A row that changes its place takes the focus out of the window.
        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is Control control &&
            list.IsVisualAncestorOf(control) ? control : null;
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
        ShowExplanation();
        if (focused is { IsFocused: false }) FocusAfter(focused, () => focused.Focus());
    }

    private void ShowExplanation() =>
        approval.IsVisible = rows.Values.Any(row => row.Status.Action == AgentAccountAction.Approve);

    private AgentAccountRowView CreateRow(AgentAccountRow row)
    {
        var view = new AgentAccountRowView(presenter, controls, row) { Dialogs = () => Dialogs };
        view.Position = () => list.Children.IndexOf(view);
        // A moved row is a new child of the list, which takes the focus only after it is measured.
        view.Moved += () => FocusAfter(view, view.FocusMore);
        view.Removed += position => FocusAfter(view, () =>
        {
            if (list.Children.Count == 0) FirstAction.Focus();
            else ((AgentAccountRowView)list.Children[Math.Clamp(position, 0, list.Children.Count - 1)]).FocusActions();
        });
        return view;
    }

    private void FocusRow(Guid id)
    {
        if (rows.TryGetValue(id, out var row)) row.FocusActions();
    }

    // An action ends some time after it was asked for. A focus that went elsewhere meanwhile, also into another window,
    // stays there: the next key would otherwise act on an account.
    private void FocusAfter(Control origin, Action focus) => FocusLater(() =>
    {
        var elsewhere = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is Control
            { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } holder and not TopLevel &&
            TopLevel.GetTopLevel(holder) is not null && holder != origin && !origin.IsVisualAncestorOf(holder);
        if (!elsewhere) focus();
    });

    // Rows that were just added cannot take the focus before they are measured.
    private static void FocusLater(Action focus) => Dispatcher.UIThread.Post(focus, DispatcherPriority.Loaded);
}
