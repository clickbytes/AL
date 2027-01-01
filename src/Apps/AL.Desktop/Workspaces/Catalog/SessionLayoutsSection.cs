using System.Data.Common;
using AL.Workspaces;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed record SessionLayoutActions(
    Func<Guid, Task<string?>> Save,
    Func<WorkspaceRestoreSelection, Task<string>> Restore,
    Func<WorkspaceSnapshot, Guid?, IReadOnlyList<WorkspacePaneRestore>> Plan,
    Func<WorkspaceSnapshotInfo, Task<string>> Delete);

/// <summary>The saved layouts of the selected session: save, look at, restore and delete.</summary>
internal sealed class SessionLayoutsSection : StackPanel, ISessionSection
{
    private const string Saving = "Saving…";
    private const string Restoring = "Restoring…";
    private readonly ListBox saved = new() { Name = "SavedLayouts", MaxHeight = 220 };
    private readonly TextBlock preview;
    private readonly TextBlock status;
    private readonly TextBlock saveReason;
    private readonly StackPanel trees = new() { Spacing = 6 };
    private readonly Button save;
    private readonly Button restore;
    private readonly Button delete;
    private readonly IBrush text;
    private readonly IBrush muted;
    private readonly IBrush accent;
    private readonly IBrush border;
    private readonly SessionLayoutActions actions;
    private readonly AgentPaneTitle titles;
    private readonly WorkspaceLayoutsPresenter presenter = new();
    private WorkspaceSnapshot? loaded;
    private SessionDetail? session;
    private Guid? chosen;
    private bool listing;
    private bool working;

    /// <summary>A layout was saved or deleted, so the session has another newest one.</summary>
    internal event Action? Changed;

    internal SessionLayoutsSection(SessionLayoutActions actions, AgentPaneTitle titles, IBrush text, IBrush muted,
        IBrush accent, IBrush border)
    {
        this.actions = actions;
        this.titles = titles;
        this.text = text;
        this.muted = muted;
        this.accent = accent;
        this.border = border;
        Spacing = 8;
        AutomationProperties.SetName(saved, "Saved layouts");
        saved.Background = Brushes.Transparent;
        saved.BorderBrush = border;
        saved.BorderThickness = new Thickness(1);
        preview = WorkspaceStyle.Label("", text);
        preview.Name = "LayoutPreview";
        preview.FontWeight = FontWeight.SemiBold;
        status = WorkspaceStyle.Label("", muted);
        status.TextWrapping = TextWrapping.Wrap;
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        saveReason = WorkspaceStyle.Label("Open this session to save a layout.", muted);
        saveReason.Name = "SaveLayoutReason";
        save = WorkspaceButtonStyle.CreateOutline("Save layout", text, border, "SaveLayout");
        restore = WorkspaceButtonStyle.CreateOutline("Restore", accent, accent, "RestoreLayout");
        delete = WorkspaceButtonStyle.CreateOutline("Delete", text, border, "DeleteSavedLayout");
        WorkspaceButtonStyle.SetIcon(save, WorkspaceIcon.Save);
        WorkspaceButtonStyle.SetIcon(restore, WorkspaceIcon.LayoutRestore);
        WorkspaceButtonStyle.SetIcon(delete, WorkspaceIcon.Trash);
        OperationButtonState.ReserveWidth(save, Saving);
        OperationButtonState.ReserveWidth(restore, Restoring);
        save.HorizontalAlignment = HorizontalAlignment.Left;
        save.Click += async (_, _) => await SaveAsync();
        restore.Click += async (_, _) => await RestoreAsync(null, restore);
        delete.Click += async (_, _) => await DeleteAsync();
        saved.SelectionChanged += async (_, _) =>
        {
            if (!listing) await PreviewAsync();
        };
        saved.ItemTemplate = new FuncDataTemplate<WorkspaceSnapshotInfo>((entry, _) =>
        {
            if (entry is null) return null;
            var detail = WorkspaceStyle.Label($"{SavedAt(entry)} · " +
                (entry.Kind == WorkspaceSnapshotKind.Named ? "Saved by you" : "Saved automatically"), muted);
            var title = WorkspaceStyle.Label(Title(entry), text);
            title.TextWrapping = TextWrapping.NoWrap;
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            ToolTip.SetTip(title, Title(entry));
            return new StackPanel { Margin = new Thickness(0, 3), Children = { title, detail } };
        });
        Children.Add(WorkspaceStyle.SectionHeading("Layouts", accent));
        Children.Add(save);
        Children.Add(saveReason);
        Children.Add(saved);
        Children.Add(new WrapPanel { ItemSpacing = 8, LineSpacing = 4, Children = { restore, delete } });
        Children.Add(status);
        Children.Add(preview);
        Children.Add(trees);
        UpdateActions();
    }

    public Control View => this;

    public void Show(SessionDetail? detail)
    {
        session = detail;
        _ = UiCommand.RunAsync(ReloadAsync, "Read saved layouts");
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        presenter.Close();
        base.OnDetachedFromVisualTree(e);
    }

    private async Task ReloadAsync()
    {
        var revision = presenter.BeginList();
        listing = true;
        ClearPreview("");
        saved.ItemsSource = null;
        if (session is not { Summary.Id: var id })
        {
            listing = false;
            return;
        }
        try
        {
            var entries = await Task.Run(() => WorkspaceStorage.Open().List(id));
            if (!presenter.IsCurrentList(revision)) return;
            saved.ItemsSource = entries;
            saved.IsVisible = entries.Count > 0;
            saved.SelectedItem = entries.FirstOrDefault(entry => entry.Id == chosen) ?? entries.FirstOrDefault();
        }
        catch (Exception failure) when (IsReadFailure(failure))
        {
            if (presenter.IsCurrentList(revision)) status.Text = $"Saved layouts could not be read. {failure.Message}";
            return;
        }
        finally
        {
            if (presenter.IsCurrentList(revision)) listing = false;
        }
        if (presenter.IsCurrentList(revision)) await PreviewAsync();
    }

    private async Task PreviewAsync()
    {
        var revision = presenter.BeginPreview();
        if (saved.SelectedItem is not WorkspaceSnapshotInfo entry)
        {
            ClearPreview("No saved layouts.");
            return;
        }
        chosen = entry.Id;
        ClearPreview("Reading layout preview…");
        try
        {
            var selection = await Task.Run(() => WorkspaceStorage.Open().Load(entry.WorkspaceId, entry.Id));
            if (!presenter.IsCurrentPreview(revision)) return;
            if (selection is null || selection.Info.WorkspaceId != entry.WorkspaceId)
            {
                ClearPreview("This layout is unavailable or uses an unsupported format.");
                return;
            }
            var panes = actions.Plan(selection, null).ToDictionary(pane => pane.PaneId);
            var live = panes.Values.Count(pane => pane.Status == WorkspaceRestoreStatus.AttachAvailable);
            preview.Text = Title(selection.Info);
            status.Text = panes.Count == 0
                ? "This session has no screens."
                : live == panes.Count
                ? live == 1 ? "One live terminal available." : $"All {live} panes can reconnect."
                : $"{live} of {panes.Count} panes can reconnect. Other panes open empty.";
            if (panes.Values.Any(pane => pane.Status == WorkspaceRestoreStatus.OwnerChanged))
                status.Text += $" {WorkspaceStyle.RestoreOwnerChangedDetail}";
            var number = 0;
            foreach (var tab in selection.Windows.SelectMany(window => window.Tabs))
                AddScreen(tab, ++number, panes);
            loaded = selection;
            UpdateActions();
        }
        catch (Exception failure) when (IsReadFailure(failure))
        {
            if (presenter.IsCurrentPreview(revision)) ClearPreview($"Layout preview unavailable. {failure.Message}");
        }
    }

    private void AddScreen(WorkspaceTabSnapshot tab, int number, IReadOnlyDictionary<Guid, WorkspacePaneRestore> panes)
    {
        trees.Children.Add(WorkspaceStyle.Label(tab.DisplayName ?? $"Screen {number}", muted));
        var names = titles.Saved(tab.Root.EnumeratePanes());
        var tree = BuildTree(tab.Root, panes, names);
        tree.Height = 190;
        tree.MaxWidth = 840;
        trees.Children.Add(tree);
        var buttons = new WrapPanel { ItemSpacing = 4, LineSpacing = 4 };
        var index = 0;
        foreach (var pane in tab.Root.EnumeratePanes())
        {
            var button = WorkspaceButtonStyle.CreateOutline(
                $"Open pane {++index} · {names[pane.Id]}",
                text, border, "RestorePane");
            WorkspaceButtonStyle.SetIcon(button, WorkspaceIcon.Terminal);
            OperationButtonState.ReserveWidth(button, Restoring);
            button.Click += async (_, _) => await RestoreAsync(pane.Id, button);
            buttons.Children.Add(button);
        }
        trees.Children.Add(buttons);
    }

    private Control BuildTree(WorkspaceNodeSnapshot node, IReadOnlyDictionary<Guid, WorkspacePaneRestore> panes,
        IReadOnlyDictionary<Guid, string> names)
    {
        if (node is WorkspaceSplitSnapshot split)
            return Divide(split.Axis, split.FirstPercent, BuildTree(split.First, panes, names),
                BuildTree(split.Second, panes, names));
        var pane = panes[node.Id];
        var live = pane.Status == WorkspaceRestoreStatus.AttachAvailable;
        var title = WorkspaceStyle.Label(names[node.Id], text);
        title.FontWeight = FontWeight.SemiBold;
        return new Border
        {
            BorderBrush = live ? accent : border, BorderThickness = new Thickness(1),
            ClipToBounds = true, Padding = new Thickness(6, 4),
            Child = new StackPanel { Children = { title, WorkspaceStyle.Label(PaneStatus(pane.Status), muted) } }
        };
    }

    private static Grid Divide(WorkspaceSplitAxis axis, int percent, Control head, Control tail)
    {
        var grid = new Grid { Children = { head, tail } };
        var first = new GridLength(percent, GridUnitType.Star);
        var second = new GridLength(100 - percent, GridUnitType.Star);
        if (axis == WorkspaceSplitAxis.Horizontal)
        {
            grid.ColumnDefinitions = new ColumnDefinitions { new(first), new(second) };
            Grid.SetColumn(tail, 1);
        }
        else
        {
            grid.RowDefinitions = new RowDefinitions { new(first), new(second) };
            Grid.SetRow(tail, 1);
        }
        return grid;
    }

    private async Task SaveAsync()
    {
        if (working || session is not { HasScreens: true, Summary.Id: var id }) return;
        working = true;
        UpdateActions();
        using var feedback = OperationButtonState.Begin(save, Saving);
        try
        {
            if (await actions.Save(id) is { } message) status.Text = message;
            else
            {
                // The new layout is the newest one, which the list then selects.
                chosen = null;
                Changed?.Invoke();
            }
        }
        finally
        {
            working = false;
            UpdateActions();
        }
    }

    private async Task DeleteAsync()
    {
        if (working || listing || saved.SelectedItem is not WorkspaceSnapshotInfo entry) return;
        working = true;
        UpdateActions();
        try
        {
            var message = await actions.Delete(entry);
            status.Text = message;
            Changed?.Invoke();
        }
        catch (Exception failure) when (IsReadFailure(failure)) { status.Text = failure.Message; }
        finally
        {
            working = false;
            UpdateActions();
        }
    }

    private async Task RestoreAsync(Guid? pane, Button button)
    {
        if (working || loaded is not { } selection) return;
        working = true;
        var revision = presenter.CurrentPreviewRevision;
        UpdateActions();
        using var feedback = OperationButtonState.Begin(button, Restoring);
        try
        {
            var result = await actions.Restore(new WorkspaceRestoreSelection(selection, pane));
            if (presenter.IsCurrentPreview(revision)) status.Text = result;
        }
        finally
        {
            working = false;
            UpdateActions();
        }
    }

    private void ClearPreview(string message)
    {
        loaded = null;
        preview.Text = "";
        status.Text = message;
        trees.Children.Clear();
        UpdateActions();
    }

    private void UpdateActions()
    {
        saved.IsEnabled = !working;
        save.IsEnabled = !working && session is { HasScreens: true };
        saveReason.IsVisible = session is { HasScreens: false };
        restore.IsEnabled = !working && loaded is not null;
        delete.IsEnabled = !working && !listing && saved.SelectedItem is not null;
        trees.IsEnabled = restore.IsEnabled;
    }

    private static bool IsReadFailure(Exception error) =>
        error is DbException or IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException;

    internal static string Title(WorkspaceSnapshotInfo entry) => entry.Name ?? "Unnamed layout";

    private static string SavedAt(WorkspaceSnapshotInfo entry) => entry.CreatedUtc.ToLocalTime().ToString("g");

    private static string PaneStatus(WorkspaceRestoreStatus status) => status switch
    {
        WorkspaceRestoreStatus.AttachAvailable => "Reconnects to the live terminal",
        WorkspaceRestoreStatus.Closed => "Terminal ended",
        WorkspaceRestoreStatus.Interrupted => "Terminal interrupted",
        WorkspaceRestoreStatus.OwnerChanged => WorkspaceStyle.RestoreOwnerChangedLabel,
        WorkspaceRestoreStatus.Unknown => "Terminal state unknown",
        _ => "Opens empty"
    };
}
