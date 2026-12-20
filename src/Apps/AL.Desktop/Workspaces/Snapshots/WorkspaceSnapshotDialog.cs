using System.Data.Common;
using AL.Workspaces;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed record WorkspaceRestoreSelection(WorkspaceSnapshot Snapshot, Guid? PaneId);

internal static class WorkspaceSnapshotDialog
{
    public static Task<WorkspaceRestoreSelection?> ChooseAsync(Window owner, WorkspaceSnapshotStore store, Guid workspaceId)
    {
        var saved = DialogList("WorkspaceSnapshots");
        var panes = DialogList("WorkspaceRestoreTargets");
        AutomationProperties.SetName(saved, "Saved workspace snapshots");
        AutomationProperties.SetName(panes, "Restore scope");
        var details = new TextBlock { Name = "WorkspaceSnapshotPreview", TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetLiveSetting(details, AutomationLiveSetting.Polite);
        var status = new TextBlock { Text = "Reading saved snapshots…", TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        var (cancel, restore) = CreateDialogActions(owner, "RestoreWorkspaceSnapshot", "Restore");
        var right = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*"), RowSpacing = 8, Children = { details, panes }
        };
        Grid.SetRow(panes, 1);
        var lists = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 14, Children = { saved, right }
        };
        Grid.SetColumn(right, 1);
        var buttons = DialogButtons(cancel, restore);
        var content = new Grid
        {
            Margin = new Thickness(16), RowDefinitions = new RowDefinitions("*,Auto,Auto"), RowSpacing = 10,
            Children = { lists, status, buttons }
        };
        Grid.SetRow(status, 1);
        Grid.SetRow(buttons, 2);
        var dialog = CreateDialog(owner, "Restore workspace snapshot", 640, content);
        dialog.Height = 410;

        IReadOnlyList<WorkspaceSnapshotInfo> entries = [];
        WorkspaceSnapshot? loaded = null;
        var targets = new List<(Guid? Id, string Label)>();
        var request = 0;
        var closed = false;
        dialog.Closed += (_, _) => closed = true;
        async Task LoadEntriesAsync()
        {
            try
            {
                entries = await Task.Run(() => store.List(workspaceId));
                if (closed) return;
                saved.ItemsSource = entries.Select(entry => $"{EntryName(entry)} · {SavedAt(entry)}").ToArray();
                if (entries.Count == 0) status.Text = "No saved snapshots for this workspace.";
                else saved.SelectedIndex = 0;
                saved.Focus();
            }
            catch (Exception failure) when (IsReadFailure(failure))
            {
                if (!closed) status.Text = "Saved snapshots could not be read.";
            }
        }
        saved.SelectionChanged += async (_, _) =>
        {
            var current = ++request;
            loaded = null;
            targets.Clear();
            panes.ItemsSource = null;
            details.Text = "";
            restore.IsEnabled = false;
            if (saved.SelectedIndex < 0) return;
            var entry = entries[saved.SelectedIndex];
            status.Text = "Reading snapshot preview…";
            try
            {
                var snapshot = await Task.Run(() => store.Load(workspaceId, entry.Id));
                if (closed || current != request) return;
                if (snapshot is null || snapshot.Info.WorkspaceId != workspaceId)
                {
                    status.Text = "This snapshot is unavailable or uses an unsupported format.";
                    return;
                }
                loaded = snapshot;
                targets.Add((null, "Entire layout"));
                AddPaneTargets(snapshot, targets);
                var tabCount = snapshot.Windows.Sum(window => window.Tabs.Length);
                details.Text = $"{EntryName(snapshot.Info)}\n{SavedAt(snapshot.Info)}\n" +
                    $"{snapshot.Windows.Length} windows · {tabCount} tabs · {targets.Count - 1} panes";
                panes.ItemsSource = targets.Select(target => target.Label).ToArray();
                panes.SelectedIndex = 0;
                status.Text = "";
            }
            catch (Exception failure) when (IsReadFailure(failure))
            {
                if (!closed && current == request) status.Text = "This snapshot could not be read.";
            }
        };
        panes.SelectionChanged += (_, _) => restore.IsEnabled = loaded is not null && panes.SelectedIndex >= 0;
        cancel.Click += (_, _) => AlDialogHost.For(owner).Close(dialog);
        restore.Click += (_, _) =>
        {
            if (loaded is { } snapshot && panes.SelectedIndex >= 0)
                AlDialogHost.For(owner).Close(dialog, new WorkspaceRestoreSelection(snapshot, targets[panes.SelectedIndex].Id));
        };
        return AlDialogHost.For(owner).ShowAsync<WorkspaceRestoreSelection?>(dialog, Theme(owner),
            () => _ = UiCommand.RunAsync(LoadEntriesAsync, "Load workspace snapshots"));
    }

    public static Task<string?> NameAsync(Window owner, string title = "Save named workspace snapshot",
        string label = "Snapshot name", string action = "Save", string? initial = null)
    {
        var input = new TextBox
        {
            Name = "WorkspaceSnapshotName", Watermark = label,
            Height = WorkspaceStyle.RowHeight, FontSize = WorkspaceStyle.FontSize
        };
        AutomationProperties.SetName(input, label);
        var validation = new TextBlock { TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetLiveSetting(validation, AutomationLiveSetting.Polite);
        var (cancel, save) = CreateDialogActions(owner, "SaveWorkspaceSnapshot", action);
        var content = new StackPanel
        {
            Margin = new Thickness(16), Spacing = 10,
            Children = { input, validation, DialogButtons(cancel, save) }
        };
        var dialog = CreateDialog(owner, title, 360, content);
        dialog.SizeToContent = SizeToContent.Height;
        input.TextChanged += (_, _) =>
        {
            save.IsEnabled = ValidName(input.Text);
            validation.Text = save.IsEnabled ? "" : $"Use 1–{WorkspaceSnapshot.MaximumNameLength} characters without control characters.";
        };
        if (initial is not null) input.Text = initial;
        cancel.Click += (_, _) => AlDialogHost.For(owner).Close(dialog);
        save.Click += (_, _) =>
        {
            if (ValidName(input.Text)) AlDialogHost.For(owner).Close(dialog, input.Text!.Trim());
        };
        return AlDialogHost.For(owner).ShowAsync<string?>(dialog, Theme(owner), () => { input.Focus(); input.SelectAll(); }, cancelOutside: true);
    }

    public static Task<(string Name, string? MarkerId)?> NameWithMarkerAsync(Window owner, string title,
        string label, string action, string? initial, string? markerId)
    {
        var input = new TextBox { Name = "WorkspaceSnapshotName", Watermark = label,
            Height = WorkspaceStyle.RowHeight, FontSize = WorkspaceStyle.FontSize };
        AutomationProperties.SetName(input, label);
        var marker = new WorkspaceMarkerPicker(markerId);
        var validation = new TextBlock { TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetLiveSetting(validation, AutomationLiveSetting.Polite);
        var (cancel, save) = CreateDialogActions(owner, "SaveWorkspaceSnapshot", action);
        var content = new StackPanel { Margin = new Thickness(16), Spacing = 10,
            Children = { input, marker, validation, DialogButtons(cancel, save) } };
        var dialog = CreateDialog(owner, title, 360, content);
        dialog.SizeToContent = SizeToContent.Height;
        input.TextChanged += (_, _) =>
        {
            save.IsEnabled = ValidName(input.Text);
            validation.Text = save.IsEnabled ? "" : $"Use 1–{WorkspaceSnapshot.MaximumNameLength} characters without control characters.";
        };
        if (initial is not null) input.Text = initial;
        cancel.Click += (_, _) => AlDialogHost.For(owner).Close(dialog);
        save.Click += (_, _) =>
        {
            if (ValidName(input.Text)) AlDialogHost.For(owner).Close(dialog, (input.Text!.Trim(), marker.SelectedMarkerId));
        };
        return AlDialogHost.For(owner).ShowAsync<(string Name, string? MarkerId)?>(dialog, Theme(owner),
            () => { input.Focus(); input.SelectAll(); }, cancelOutside: true);
    }

    private static TerminalTheme Theme(Window owner) => owner switch
    {
        TerminalWindow window => window.DialogTheme,
        PaneWorkspaceWindow window => window.DialogTheme,
        _ => TerminalTheme.Carbon
    };

    private static bool ValidName(string? text) => text?.Trim() is { Length: > 0 and <= WorkspaceSnapshot.MaximumNameLength } name &&
        !name.Any(char.IsControl);

    private static Window CreateDialog(Window owner, string title, int width, Control content) => new()
    {
        Title = title, Width = width, CanResize = false, ShowInTaskbar = false,
        WindowStartupLocation = WindowStartupLocation.CenterOwner,
        RequestedThemeVariant = owner.ActualThemeVariant, Content = content
    };

    private static (Button Cancel, Button Accept) CreateDialogActions(Window owner, string acceptName, string action)
    {
        var theme = Theme(owner);
        var cancel = WorkspaceButtonStyle.CreateThemed("Cancel", WorkspaceButtonVariant.Secondary, theme);
        cancel.IsCancel = true;
        var accept = WorkspaceButtonStyle.CreateThemed(action, WorkspaceButtonVariant.Primary, theme);
        accept.Name = acceptName;
        accept.IsDefault = true;
        accept.IsEnabled = false;
        cancel.Padding = accept.Padding = new Thickness(10, 0);
        return (cancel, accept);
    }

    private static StackPanel DialogButtons(Button cancel, Button accept) => new()
    {
        Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8,
        Children = { cancel, accept }
    };

    private static ListBox DialogList(string name) => new()
    {
        Name = name, FontSize = WorkspaceStyle.FontSize, MinHeight = 0,
        BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1), Padding = new Thickness(4)
    };

    private static bool IsReadFailure(Exception failure) =>
        failure is DbException or IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException;

    private static string SavedAt(WorkspaceSnapshotInfo entry) => $"{entry.CreatedUtc:yyyy-MM-dd HH:mm} UTC";

    private static string EntryName(WorkspaceSnapshotInfo entry) => entry.Kind == WorkspaceSnapshotKind.Automatic
        ? entry.Name is { } name ? $"{name} (automatic)" : "Automatic snapshot"
        : entry.Name ?? "Named snapshot";

    private static void AddPaneTargets(WorkspaceSnapshot snapshot, List<(Guid? Id, string Label)> targets)
    {
        for (var window = 0; window < snapshot.Windows.Length; window++)
        {
            var tabs = snapshot.Windows[window].Tabs;
            for (var tab = 0; tab < tabs.Length; tab++)
            {
                var number = 0;
                foreach (var pane in EnumeratePanes(tabs[tab].Root))
                    targets.Add((pane.Id, $"Window {window + 1} · Screen {tab + 1} · Pane {++number} · {WorkspaceStyle.ProfileLabel(pane.ProfileId)}"));
            }
        }
    }

    private static IEnumerable<WorkspacePaneSnapshot> EnumeratePanes(WorkspaceNodeSnapshot node) => node switch
    {
        WorkspacePaneSnapshot pane => [pane],
        WorkspaceSplitSnapshot split => EnumeratePanes(split.First).Concat(EnumeratePanes(split.Second)),
        _ => []
    };
}
