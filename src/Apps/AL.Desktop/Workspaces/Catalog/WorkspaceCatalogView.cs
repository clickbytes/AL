using AL.Workspaces;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using System.Data.Common;

namespace AL.Desktop;

// The list is persistent workspace identity. Selecting an entry loads only that entry's history.
internal sealed class WorkspaceCatalogView : Border
{
    private readonly ListBox list = new() { Name = "FullSessionList", Background = Brushes.Transparent };
    private readonly TextBlock summary;
    private readonly TextBlock status;
    private readonly TextBox name = new() { Name = "FullSessionName", Watermark = "Session name", MinWidth = 160 };
    private readonly Button resume;
    private readonly Button rename;
    private readonly Button create;
    private readonly Button history;
    private readonly Button delete;
    private readonly Guid currentId;
    private readonly Func<Guid, bool, Task<string>> open;
    private readonly Func<Task> newSession;
    private readonly StackPanel tree = new() { Spacing = 6 };
    private readonly WorkspaceThumbnail thumbnail;
    private readonly IBrush text;
    private readonly IBrush muted;
    private readonly WorkspaceCatalogPresenter presenter = new();
    private HashSet<string> duplicateTitles = new(StringComparer.OrdinalIgnoreCase);
    private bool busy;
    private bool reloading;
    internal event Action<Guid, string>? Renamed;
    internal Func<string?>? CurrentTitle { get; set; }
    internal Func<WorkspaceCatalogEntry, Task<string>>? DeleteSavedSession { get; set; }

    internal WorkspaceCatalogView(Guid currentId, Func<Guid, bool, Task<string>> open, Func<Task> newSession,
        IBrush text, IBrush muted, IBrush accent, IBrush border, IBrush background)
    {
        this.currentId = currentId;
        this.open = open;
        this.newSession = newSession;
        thumbnail = new WorkspaceThumbnail(text, muted, border, accent);
        this.text = text;
        this.muted = muted;
        Background = background;
        name.Background = background;
        name.Foreground = text;
        name.BorderBrush = border;
        AutomationProperties.SetName(name, "Session name");
        list.Foreground = text;
        AutomationProperties.SetName(list, "Sessions");
        list.ItemTemplate = new FuncDataTemplate<WorkspaceCatalogEntry>((entry, _) =>
        {
            if (entry is null) return new TextBlock();
            var title = DisplayName(entry);
            if (duplicateTitles.Contains(title) && entry.WorkspaceId != currentId)
                title += $" · {entry.WorkspaceId.ToString("N")[..4]}";
            var label = WorkspaceStyle.Label(entry.WorkspaceId == currentId ? $"{title} · Current" : title,
                entry.WorkspaceId == currentId ? accent : text);
            label.TextWrapping = TextWrapping.NoWrap;
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            ToolTip.SetTip(label, $"{entry.Name} · {entry.WorkspaceId:D}");
            return label;
        });
        status = WorkspaceStyle.Label("", muted);
        summary = WorkspaceStyle.Label("", text);
        summary.Name = "FullSessionSummary";
        summary.FontWeight = FontWeight.SemiBold;
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        resume = WorkspaceButtonStyle.CreateOutline("Resume session", accent, accent, "ResumeFullSession");
        rename = WorkspaceButtonStyle.CreateOutline("Rename", text, border, "RenameFullSession");
        create = WorkspaceButtonStyle.CreateOutline("New session", accent, accent, "NewFullSession");
        history = WorkspaceButtonStyle.CreateOutline("Saved layouts", text, border, "FullSessionHistory");
        delete = WorkspaceButtonStyle.CreateOutline("Delete saved session…", text, border, "DeleteSavedSession");
        WorkspaceButtonStyle.SetIcon(resume, WorkspaceIcon.Resume);
        WorkspaceButtonStyle.SetIcon(rename, WorkspaceIcon.Rename);
        WorkspaceButtonStyle.SetIcon(create, WorkspaceIcon.Plus);
        WorkspaceButtonStyle.SetIcon(history, WorkspaceIcon.Layout);
        WorkspaceButtonStyle.SetIcon(delete, WorkspaceIcon.Trash);
        var title = WorkspaceStyle.Label("Sessions", text);
        title.FontWeight = FontWeight.SemiBold;
        title.FontSize = 14;
        title.VerticalAlignment = VerticalAlignment.Center;
        var header = new DockPanel { Children = { create, title } };
        DockPanel.SetDock(create, Dock.Right);
        list.SelectionChanged += async (_, _) => { if (!reloading) await PreviewAsync(); };
        name.TextChanged += (_, _) => EnableActions();
        const string opening = "Opening session…";
        const string loading = "Loading layouts…";
        OperationButtonState.ReserveWidth(resume, opening);
        OperationButtonState.ReserveWidth(history, loading);
        resume.Click += async (_, _) => await RunAsync(id => open(id, false), resume, opening);
        history.Click += async (_, _) => await RunAsync(id => open(id, true), history, loading);
        delete.Click += async (_, _) =>
        {
            if (Selected is not { } entry || DeleteSavedSession is not { } handler) return;
            await RunAsync(_ => handler(entry));
            await RefreshAsync(null);
        };
        rename.Click += async (_, _) => await RenameAsync();
        create.Click += async (_, _) => await RunAsync(async _ => { await newSession(); return ""; });
        name.Height = 26;
        name.MinHeight = 0;
        name.CornerRadius = new CornerRadius(0);
        name.Padding = new Thickness(7, 0);
        name.VerticalContentAlignment = VerticalAlignment.Center;
        var detail = new StackPanel
        {
            Spacing = 8, Margin = new Thickness(16, 8), MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Left,
            Children =
            {
                WorkspaceStyle.SectionHeading("Session name", muted),
                new WrapPanel { ItemSpacing = 6, LineSpacing = 4, Children = { name, rename } },
                summary,
                new WrapPanel { ItemSpacing = 6, LineSpacing = 4, Children = { resume, history, delete } },
                status, tree
            }
        };
        var right = new ScrollViewer { Content = detail };
        right.SizeChanged += (_, e) => detail.Width = Math.Clamp(e.NewSize.Width - 52, 0, 640);
        var rightShadows = new ScrollEdgeShadows(right);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("0.4*,*"), Children = { list, rightShadows } };
        Grid.SetColumn(rightShadows, 1);
        grid.ColumnDefinitions[0].MaxWidth = 270;
        grid.ColumnDefinitions[0].MinWidth = 125;
        list.BorderThickness = new Thickness(0, 0, 1, 0);
        list.BorderBrush = border;
        var content = new Border { Child = grid, BorderBrush = border, BorderThickness = new Thickness(0, 1, 0, 0) };
        header.Margin = new Thickness(0, 0, 0, 8);
        DockPanel.SetDock(header, Dock.Top);
        Child = new DockPanel { Margin = new Thickness(12), Children = { header, content } };
        EnableActions();
    }

    private WorkspaceCatalogEntry? Selected => list.SelectedItem as WorkspaceCatalogEntry;

    internal static string DisplayName(WorkspaceCatalogEntry entry)
    {
        var title = entry.Name == $"Workspace {entry.WorkspaceId:D}"
            ? entry.WorkspaceId == WorkspaceStorage.LegacyWorkspaceId ? "Earlier layouts" : $"Session {entry.WorkspaceId.ToString("N")[..8]}"
            : entry.Name;
        return title;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        presenter.Close();
        base.OnDetachedFromVisualTree(e);
    }

    internal async Task RefreshAsync(Guid? preferred = null)
    {
        var request = presenter.BeginList();
        reloading = true;
        EnableActions();
        status.Text = "Reading sessions…";
        try
        {
            var entries = await Task.Run(() => WorkspaceStorage.Catalog().List());
            if (!presenter.IsCurrent(request)) return;
            var current = entries.FirstOrDefault(e => e.WorkspaceId == currentId) ?? new(currentId, CurrentTitle?.Invoke() ?? "Session");
            var rows = entries.Where(e => e.WorkspaceId != currentId).Prepend(current).ToArray();
            duplicateTitles = rows.GroupBy(DisplayName, StringComparer.OrdinalIgnoreCase)
                .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            list.ItemsSource = rows;
            list.SelectedItem = entries.FirstOrDefault(e => e.WorkspaceId == preferred) ?? current;
        }
        catch (Exception failure) when (IsReadFailure(failure))
        {
            if (presenter.IsCurrent(request))
            {
                list.ItemsSource = null;
                tree.Children.Clear();
                summary.Text = "";
                status.Text = $"Cannot list sessions. {failure.Message}";
            }
            return;
        }
        finally
        {
            if (presenter.IsCurrent(request)) { reloading = false; EnableActions(); }
        }
        if (presenter.IsCurrent(request)) await PreviewAsync();
    }

    private async Task PreviewAsync()
    {
        var request = presenter.BeginPreview();
        var selected = Selected;
        tree.Children.Clear();
        summary.Text = "";
        status.Text = "";
        name.Text = selected is null ? "" : DisplayName(selected);
        EnableActions();
        if (selected is null) return;
        try
        {
            var snapshot = await Task.Run(() => WorkspaceStorage.Open().LatestCompatible(selected.WorkspaceId));
            if (!presenter.IsCurrent(request, selected.WorkspaceId, Selected?.WorkspaceId, this.IsAttachedToVisualTree())) return;
            if (snapshot is null)
            {
                status.Text = selected.WorkspaceId == currentId
                    ? "This window has no saved layout yet." : "No compatible layout is available.";
                return;
            }
            var screens = snapshot.Windows.SelectMany(window => window.Tabs).ToArray();
            var terminals = screens.SelectMany(screen => screen.Root.EnumeratePanes())
                .Select(pane => pane.Session).OfType<WorkspaceSessionLink>().Distinct().Count();
            var totals = $"{screens.Length} {(screens.Length == 1 ? "screen" : "screens")} · " +
                $"{terminals} saved {(terminals == 1 ? "terminal" : "terminals")}";
            var marker = snapshot.Windows.FirstOrDefault(w => w.MarkerId is not null)?.MarkerId;
            summary.Text = marker is null ? totals : $"{WorkspaceMarkerCaption.Format(DisplayName(selected), marker)} · {totals}";
            status.Text = $"Last saved {snapshot.Info.CreatedUtc.ToLocalTime():g}";
            var offset = 0;
            foreach (var window in snapshot.Windows)
            {
                tree.Children.Add(thumbnail.Window(window, offset));
                offset += window.Tabs.Length;
            }
            for (int i = 0; i < screens.Length; i++)
            {
                var screen = screens[i];
                var label = WorkspaceStyle.Label(WorkspaceMarkerCaption.Format(screen.DisplayName ?? $"Screen {i + 1}",
                    screen.MarkerId), text);
                label.FontWeight = FontWeight.SemiBold;
                tree.Children.Add(label);
                foreach (var pane in screen.Root.EnumeratePanes())
                    tree.Children.Add(WorkspaceStyle.Label($"    {pane.DisplayName ?? WorkspaceStyle.ProfileLabel(pane.ProfileId)}" +
                        (pane.Session is null ? " · unbound" : "") + (pane.Id == screen.ActivePaneId ? " · focused" : ""), muted));
            }
        }
        catch (Exception failure) when (IsReadFailure(failure))
        {
            if (presenter.IsCurrent(request)) status.Text = $"Cannot read this session. {failure.Message}";
        }
    }

    private async Task RenameAsync()
    {
        var value = name.Text?.Trim();
        if (!ValidName(value) || Selected is not { } entry) return;
        await RunAsync(async id =>
        {
            await Task.Run(() =>
            {
                var catalog = WorkspaceStorage.Catalog();
                if (catalog.Rename(id, value!)) return;
                if (id != currentId) throw new InvalidOperationException("The selected session is unavailable.");
                catalog.Create(id, value!);
            });
            Renamed?.Invoke(id, value!);
            await RefreshAsync(entry.WorkspaceId);
            return "Session renamed.";
        });
    }

    private async Task RunAsync(Func<Guid, Task<string>> action, Button? button = null, string? pending = null)
    {
        if (busy || reloading || Selected is not { } selected) return;
        busy = true;
        presenter.BeginPreview();
        EnableActions();
        using var feedback = button is not null && pending is not null ? OperationButtonState.Begin(button, pending) : null;
        try { status.Text = await action(selected.WorkspaceId); }
        catch (Exception failure) when (IsReadFailure(failure)) { status.Text = failure.Message; }
        finally { busy = false; EnableActions(); }
    }

    private void EnableActions()
    {
        list.IsEnabled = !busy && !reloading;
        resume.IsEnabled = history.IsEnabled = name.IsEnabled = create.IsEnabled = list.IsEnabled && Selected is not null;
        rename.IsEnabled = name.IsEnabled && ValidName(name.Text?.Trim());
        delete.IsEnabled = list.IsEnabled && Selected is { } entry && entry.WorkspaceId != currentId;
    }

    private static bool ValidName(string? value) => value is { Length: > 0 and <= WorkspaceSnapshot.MaximumNameLength }
        && !value.Any(char.IsControl);

    private static bool IsReadFailure(Exception error) =>
        error is IOException or DbException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException;
}
