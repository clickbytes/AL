using System.Data.Common;
using AL.Workspaces;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;

namespace AL.Desktop;

internal sealed class LayoutsView : Border
{
    private const string Saving = "Saving…";
    private const string Restoring = "Restoring…";
    private readonly TextBox name = new()
    {
        Name = "LayoutName", Watermark = "Layout name", Width = 158, Height = WorkspaceStyle.RowHeight,
        MinHeight = 0, FontSize = WorkspaceStyle.FontSize, Padding = new Thickness(6, 0),
        VerticalContentAlignment = VerticalAlignment.Center, CornerRadius = new()
    };
    private readonly ListBox saved = new() { Name = "SavedLayouts", FontSize = WorkspaceStyle.FontSize };
    private readonly TextBlock preview;
    private readonly TextBlock status;
    private readonly StackPanel trees = new() { Spacing = 6 };
    private readonly Button save;
    private readonly Button snapshot;
    private readonly Button restore;
    private readonly Button delete;
    private readonly IBrush text;
    private readonly IBrush muted;
    private readonly IBrush accent;
    private readonly IBrush border;
    private readonly Func<WorkspaceSnapshotKind, string?, Task<(Guid? Id, string Message)>> saveSnapshot;
    private readonly Func<WorkspaceRestoreSelection, Task<string>> restoreSnapshot;
    private readonly Func<WorkspaceSnapshot, Guid?, IReadOnlyList<WorkspacePaneRestore>> plan;
    private readonly Guid workspaceId;
    private WorkspaceSnapshot? loaded;
    private Guid? preferredId;
    private readonly WorkspaceLayoutsPresenter presenter = new();
    private bool listing;
    private bool saving;
    private bool restoring;
    internal Func<WorkspaceSnapshotInfo, Task<string>>? DeleteSavedLayout { get; set; }

    internal LayoutsView(Guid workspaceId, IBrush surface, IBrush background, IBrush text, IBrush muted, IBrush accent, IBrush border,
        Func<WorkspaceSnapshotKind, string?, Task<(Guid? Id, string Message)>> saveSnapshot,
        Func<WorkspaceRestoreSelection, Task<string>> restoreSnapshot,
        Func<WorkspaceSnapshot, Guid?, IReadOnlyList<WorkspacePaneRestore>> plan)
    {
        this.workspaceId = workspaceId;
        this.text = text;
        this.muted = muted;
        this.accent = accent;
        this.border = border;
        this.saveSnapshot = saveSnapshot;
        this.restoreSnapshot = restoreSnapshot;
        this.plan = plan;
        Background = background;
        name.Background = background;
        name.Foreground = text;
        name.BorderBrush = border;
        AutomationProperties.SetName(name, "Layout name");
        AutomationProperties.SetName(saved, "Saved layouts");
        preview = WorkspaceStyle.Label("", text);
        preview.Name = "LayoutPreview";
        preview.FontWeight = FontWeight.SemiBold;
        status = WorkspaceStyle.Label("", muted);
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        save = WorkspaceButtonStyle.CreateOutline("Save current layout", text, border, "SaveLayout");
        snapshot = WorkspaceButtonStyle.CreateOutline("Take a snapshot", text, border, "TakeLayoutSnapshot");
        restore = WorkspaceButtonStyle.CreateOutline("Restore layout", accent, accent, "RestoreLayout");
        delete = WorkspaceButtonStyle.CreateOutline("Delete saved layout…", text, border, "DeleteSavedLayout");
        WorkspaceButtonStyle.SetIcon(save, WorkspaceIcon.Save);
        WorkspaceButtonStyle.SetIcon(snapshot, WorkspaceIcon.Snapshot);
        WorkspaceButtonStyle.SetIcon(restore, WorkspaceIcon.LayoutRestore);
        WorkspaceButtonStyle.SetIcon(delete, WorkspaceIcon.Trash);
        OperationButtonState.ReserveWidth(save, Saving);
        OperationButtonState.ReserveWidth(snapshot, Saving);
        OperationButtonState.ReserveWidth(restore, Restoring);
        delete.IsEnabled = false;
        delete.Click += async (_, _) => await DeleteAsync();
        restore.HorizontalAlignment = HorizontalAlignment.Left;
        restore.IsEnabled = save.IsEnabled = false;
        restore.Click += async (_, _) => await RestoreAsync(null, restore);
        save.Click += async (_, _) => await SaveAsync(WorkspaceSnapshotKind.Named);
        snapshot.Click += async (_, _) => await SaveAsync(WorkspaceSnapshotKind.Automatic);
        name.TextChanged += (_, _) => UpdateActions();
        name.KeyDown += async (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            await SaveAsync(WorkspaceSnapshotKind.Named);
        };
        saved.SelectionChanged += async (_, _) =>
        {
            if (!listing) await PreviewAsync();
        };
        saved.Background = surface;
        saved.MaxHeight = 290;
        saved.Styles.Add(new Style(selector => selector.OfType<ListBoxItem>())
        {
            Setters =
            {
                new Setter(ListBoxItem.HeightProperty, (double)WorkspaceStyle.RowHeight),
                new Setter(ListBoxItem.MinHeightProperty, 0d),
                new Setter(ListBoxItem.PaddingProperty, new Thickness(8, 0)),
                new Setter(ListBoxItem.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch)
            }
        });
        saved.ItemTemplate = new FuncDataTemplate<WorkspaceSnapshotInfo>((entry, _) =>
        {
            if (entry is null) return null;
            var date = WorkspaceStyle.Label($"{entry.CreatedUtc:MM-dd HH:mm} UTC", muted);
            date.Margin = new Thickness(4, 0, 0, 0);
            var title = WorkspaceStyle.Label(Title(entry), text);
            title.TextWrapping = TextWrapping.NoWrap;
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            ToolTip.SetTip(title, Title(entry));
            DockPanel.SetDock(date, Dock.Right);
            return new DockPanel { Children = { date, title } };
        });

        var actions = new WrapPanel { ItemSpacing = 6, LineSpacing = 4, Children = { name, save, snapshot } };
        var historyTitle = WorkspaceStyle.Label("Saved layouts", text);
        historyTitle.FontWeight = FontWeight.SemiBold;
        historyTitle.VerticalAlignment = VerticalAlignment.Center;
        var toggle = WorkspaceButtonStyle.CreateOutline("", text, border, "ToggleLayoutHistory");
        toggle.Content = WorkspaceStyle.Icon(WorkspaceIcon.Sidebar);
        toggle.Width = 28;
        var historyHeader = new DockPanel { Margin = new Thickness(4), Children = { toggle, historyTitle } };
        DockPanel.SetDock(toggle, Dock.Left);
        var history = new DockPanel { Children = { historyHeader, saved } };
        DockPanel.SetDock(historyHeader, Dock.Top);
        var sidebar = new Border
        {
            Name = "SavedLayoutsSidebar", Background = surface, BorderBrush = border,
            BorderThickness = new Thickness(0, 0, 1, 0), Child = history
        };

        var footerActions = new WrapPanel { ItemSpacing = 8, LineSpacing = 4, Children = { restore, delete } };
        var footer = new Border
        {
            BorderBrush = border, BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(12, 8), Child = footerActions
        };
        var details = new ScrollEdgeShadows(new ScrollViewer
        {
            Content = new StackPanel { Margin = new Thickness(12), Spacing = 8, Children = { preview, status, trees } }
        });
        actions.Margin = new Thickness(12, 8);
        var detail = new DockPanel { Children = { actions, footer, details } };
        DockPanel.SetDock(actions, Dock.Top);
        DockPanel.SetDock(footer, Dock.Bottom);
        var master = new Grid { ColumnDefinitions = new ColumnDefinitions("248,*"), Children = { sidebar, detail } };
        Grid.SetColumn(detail, 1);

        bool historyOpen = true;
        void UpdateHistory()
        {
            var label = historyOpen ? "Collapse layout history" : "Expand layout history";
            AutomationProperties.SetName(toggle, label);
            ToolTip.SetTip(toggle, label);
            historyTitle.IsVisible = saved.IsVisible = historyOpen;
            master.ColumnDefinitions[0].Width = new GridLength(historyOpen ? Bounds.Width is > 0 and < 760 ? 184 : 248 : 36);
        }
        toggle.Click += (_, _) => { historyOpen = !historyOpen; UpdateHistory(); };
        SizeChanged += (_, _) => UpdateHistory();
        UpdateHistory();
        Child = master;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        presenter.Close();
        base.OnDetachedFromVisualTree(e);
    }

    internal void Refresh() => _ = ReloadAsync();

    private async Task DeleteAsync()
    {
        if (saving || restoring || listing || DeleteSavedLayout is not { } handler ||
            saved.SelectedItem is not WorkspaceSnapshotInfo { Kind: WorkspaceSnapshotKind.Named } entry) return;
        saving = true;
        UpdateActions();
        try
        {
            var message = await handler(entry);
            await ReloadAsync();
            status.Text = message;
        }
        catch (Exception failure) when (IsReadFailure(failure)) { status.Text = failure.Message; }
        finally { saving = false; UpdateActions(); }
    }

    private async Task ReloadAsync()
    {
        if (!this.IsAttachedToVisualTree()) return;
        var revision = presenter.BeginList();
        var selected = preferredId ?? (saved.SelectedItem as WorkspaceSnapshotInfo)?.Id;
        listing = true;
        ClearPreview("Reading saved layouts…");
        try
        {
            var entries = await Task.Run(() => WorkspaceStorage.Open().List(workspaceId));
            if (!presenter.IsCurrentList(revision)) return;
            saved.ItemsSource = entries;
            saved.SelectedItem = entries.FirstOrDefault(entry => entry.Id == selected) ?? entries.FirstOrDefault();
            if (saved.SelectedItem is WorkspaceSnapshotInfo entry && entry.Id == preferredId) preferredId = null;
            if (saved.SelectedItem is not null) saved.ScrollIntoView(saved.SelectedItem);
        }
        catch (Exception failure) when (IsReadFailure(failure))
        {
            if (presenter.IsCurrentList(revision))
            {
                saved.ItemsSource = null;
                status.Text = $"Saved layouts could not be read. {failure.Message}";
            }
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
            ClearPreview("No saved layouts. Name the current layout above to keep it.");
            return;
        }
        ClearPreview("Reading layout preview…");
        try
        {
            var selection = await Task.Run(() => WorkspaceStorage.Open().Load(workspaceId, entry.Id));
            if (!presenter.IsCurrentPreview(revision)) return;
            if (selection is null || selection.Info.WorkspaceId != workspaceId)
            {
                ClearPreview("This layout is unavailable or uses an unsupported format.");
                return;
            }
            var panes = plan(selection, null).ToDictionary(pane => pane.PaneId);
            var live = panes.Values.Count(pane => pane.Status == WorkspaceRestoreStatus.AttachAvailable);
            preview.Text = Title(selection.Info);
            status.Text = live == panes.Count
                ? live == 1 ? "One live terminal available." : $"All {live} panes can reconnect."
                : $"{live} of {panes.Count} panes can reconnect. Other panes open empty.";
            if (panes.Values.Any(pane => pane.Status == WorkspaceRestoreStatus.OwnerChanged))
                status.Text += $" {WorkspaceStyle.RestoreOwnerChangedDetail}";
            for (var window = 0; window < selection.Windows.Length; window++)
            for (var tab = 0; tab < selection.Windows[window].Tabs.Length; tab++)
            {
                var root = selection.Windows[window].Tabs[tab].Root;
                var screenName = selection.Windows[window].Tabs[tab].DisplayName ?? $"Screen {tab + 1}";
                trees.Children.Add(WorkspaceStyle.Label($"Window {window + 1} · {screenName}", muted));
                var tree = BuildTree(root, panes);
                tree.Height = 190;
                tree.Width = Math.Min(840, trees.Bounds.Width);
                tree.HorizontalAlignment = HorizontalAlignment.Left;
                var treeRow = new Border { Child = tree };
                treeRow.SizeChanged += (_, e) => tree.Width = Math.Min(840, e.NewSize.Width);
                trees.Children.Add(treeRow);
                var buttons = new WrapPanel { ItemSpacing = 4, LineSpacing = 4 };
                var index = 0;
                foreach (var pane in root.EnumeratePanes())
                {
                    var button = WorkspaceButtonStyle.CreateOutline(
                        $"Open pane {++index} · {pane.DisplayName ?? WorkspaceStyle.ProfileLabel(pane.ProfileId)}",
                        text, border, "RestorePane");
                    WorkspaceButtonStyle.SetIcon(button, WorkspaceIcon.Terminal);
                    OperationButtonState.ReserveWidth(button, Restoring);
                    button.Click += async (_, _) => await RestoreAsync(pane.Id, button);
                    buttons.Children.Add(button);
                }
                trees.Children.Add(buttons);
            }
            loaded = selection;
            UpdateActions();
        }
        catch (Exception failure) when (IsReadFailure(failure))
        {
            if (presenter.IsCurrentPreview(revision)) ClearPreview($"Layout preview unavailable. {failure.Message}");
        }
    }

    private Control BuildTree(WorkspaceNodeSnapshot node, IReadOnlyDictionary<Guid, WorkspacePaneRestore> panes)
    {
        if (node is WorkspaceSplitSnapshot split)
            return WorkspaceThumbnail.Divide(split.Axis, split.FirstPercent, BuildTree(split.First, panes),
                BuildTree(split.Second, panes));
        var pane = panes[node.Id];
        var live = pane.Status == WorkspaceRestoreStatus.AttachAvailable;
        var title = WorkspaceStyle.Label(((WorkspacePaneSnapshot)node).DisplayName ?? WorkspaceStyle.ProfileLabel(pane.ProfileId), text);
        title.FontWeight = FontWeight.SemiBold;
        return new Border
        {
            BorderBrush = live ? accent : border, BorderThickness = new Thickness(1),
            ClipToBounds = true, Padding = new Thickness(6, 4),
            Child = new StackPanel { Children = { title, WorkspaceStyle.Label(PaneStatus(pane.Status), muted) } }
        };
    }

    private async Task SaveAsync(WorkspaceSnapshotKind kind)
    {
        if (saving || restoring || kind == WorkspaceSnapshotKind.Named && !ValidName(name.Text)) return;
        var draft = name.Text;
        saving = true;
        UpdateActions();
        using var feedback = OperationButtonState.Begin(kind == WorkspaceSnapshotKind.Named ? save : snapshot, Saving);
        try
        {
            var result = await saveSnapshot(kind, kind == WorkspaceSnapshotKind.Named ? draft!.Trim() : null);
            if (result.Id is not { } id)
            {
                status.Text = result.Message;
                return;
            }
            if (kind == WorkspaceSnapshotKind.Named && name.Text == draft) name.Clear();
            preferredId = id;
            await ReloadAsync();
        }
        finally
        {
            saving = false;
            UpdateActions();
        }
    }

    private async Task RestoreAsync(Guid? pane, Button button)
    {
        if (restoring || saving || loaded is not { } selection || !this.IsAttachedToVisualTree()) return;
        restoring = true;
        var revision = presenter.CurrentPreviewRevision;
        UpdateActions();
        using var feedback = OperationButtonState.Begin(button, Restoring);
        try
        {
            var result = await restoreSnapshot(new WorkspaceRestoreSelection(selection, pane));
            if (presenter.IsCurrentPreview(revision)) status.Text = result;
        }
        finally
        {
            restoring = false;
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
        saved.IsEnabled = !saving && !restoring;
        save.IsEnabled = !saving && !restoring && ValidName(name.Text);
        snapshot.IsEnabled = !saving && !restoring;
        restore.IsEnabled = !saving && !restoring && loaded is not null;
        delete.IsEnabled = !saving && !restoring && !listing &&
            saved.SelectedItem is WorkspaceSnapshotInfo { Kind: WorkspaceSnapshotKind.Named };
        trees.IsEnabled = restore.IsEnabled;
    }

    private static bool ValidName(string? value) =>
        value?.Trim() is { Length: > 0 and <= WorkspaceSnapshot.MaximumNameLength } clean && !clean.Any(char.IsControl);

    private static bool IsReadFailure(Exception error) =>
        error is DbException or IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException;

    private static string Title(WorkspaceSnapshotInfo entry) => entry.Name ?? "Automatic snapshot";

    private static string PaneStatus(WorkspaceRestoreStatus status) => status switch
    {
        WorkspaceRestoreStatus.AttachAvailable => "Reconnects to the live terminal",
        WorkspaceRestoreStatus.Closed => "Session ended",
        WorkspaceRestoreStatus.Interrupted => "Session interrupted",
        WorkspaceRestoreStatus.OwnerChanged => WorkspaceStyle.RestoreOwnerChangedLabel,
        WorkspaceRestoreStatus.Unknown => "Session availability unknown",
        _ => "Opens empty"
    };
}
