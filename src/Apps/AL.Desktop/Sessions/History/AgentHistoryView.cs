using System.Data.Common;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace AL.Desktop;

/// <summary>The recorded agent runs and what can be done with the selected one. It reads and starts nothing itself.</summary>
internal sealed class AgentHistoryView : Border
{
    private sealed record ProjectChoice(Guid? Id, string Label)
    {
        public override string ToString() => Label;
    }

    private const string Retention = "AL keeps these records for 90 days. Deleting removes only AL’s record, not the " +
        "conversation in the CLI. No conversation text is stored.";

    private readonly ListBox list = new() { Name = "AgentHistoryList", Background = Brushes.Transparent };
    private readonly ComboBox filter = new() { Name = "AgentHistoryProject", MinWidth = 150, MaxWidth = 260, Height = WorkspaceStyle.TitleHeight, MinHeight = 0, FontSize = WorkspaceStyle.FontSize };
    private readonly StackPanel detail = new() { Spacing = 8, Margin = new Thickness(16, 8), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly WrapPanel folderBar = new() { Name = "AgentHistoryFolder", ItemSpacing = 8, LineSpacing = 4, Margin = new Thickness(0, 0, 0, 6) };
    private readonly TextBlock status;
    private readonly Button refresh;
    private readonly Button deleteAll;
    private readonly IBrush text;
    private readonly IBrush muted;
    private readonly IBrush accent;
    private readonly IBrush border;
    private AgentHistoryData? data;
    private IReadOnlyList<AgentHistoryRow> rows = [];
    private Guid? project;
    private long requested;
    private bool busy;
    private bool rendering;
    // Longer than the host needs to record the end of a run.
    private readonly DispatcherTimer settled = new() { Interval = TimeSpan.FromSeconds(1.5) };
    private AgentHistoryRow? shownDetail;
    private (Guid?, string?, bool)? shownFolder;

    internal Func<Task<AgentHistoryData>>? Load { get; set; }
    /// <summary>The last argument asks for another folder than that of the run.</summary>
    internal Func<AgentHistoryRow, AgentHistoryConversation, bool, Task<string>>? Resume { get; set; }
    internal Func<Guid, Task<string>>? GoTo { get; set; }
    /// <summary>Asks for confirmation first.</summary>
    internal Func<IReadOnlyList<Guid>, Task<string>>? Delete { get; set; }
    internal Func<Guid, Task<string>>? ChangeFolder { get; set; }

    internal AgentHistoryView(IBrush text, IBrush muted, IBrush accent, IBrush border, IBrush background)
    {
        this.text = text;
        this.muted = muted;
        this.accent = accent;
        this.border = border;
        Background = background;
        status = WorkspaceStyle.Label("", muted);
        status.Name = "AgentHistoryStatus";
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        list.Foreground = filter.Foreground = text;
        list.BorderThickness = new Thickness(0, 0, 1, 0);
        list.BorderBrush = border;
        list.ItemTemplate = new FuncDataTemplate<AgentHistoryRow>((row, _) => row is null ? new TextBlock() : Item(row));
        AutomationProperties.SetName(list, "Agent runs");
        AutomationProperties.SetName(filter, "Project");
        refresh = WorkspaceButtonStyle.CreateOutline("Refresh", text, border, "RefreshAgentHistory");
        WorkspaceButtonStyle.SetIcon(refresh, WorkspaceIcon.Refresh);
        deleteAll = WorkspaceButtonStyle.CreateOutline("Delete ended runs…", text, border, "DeleteEndedRuns");
        WorkspaceButtonStyle.SetIcon(deleteAll, WorkspaceIcon.Trash);
        var title = WorkspaceStyle.Label("Agent history", text);
        title.FontWeight = FontWeight.SemiBold;
        title.FontSize = 14;
        title.Margin = new Thickness(0, 0, 8, 0);
        var header = new WrapPanel { ItemSpacing = 8, LineSpacing = 4, Children = { title, filter, refresh, deleteAll } };
        var notice = WorkspaceStyle.Label(Retention, muted);
        notice.Margin = new Thickness(0, 6);
        var top = new StackPanel { Children = { header, notice, folderBar, status } };
        var right = new ScrollViewer { Content = detail };
        right.SizeChanged += (_, e) => detail.Width = Math.Max(0, Math.Min(e.NewSize.Width - 32, 640));
        var shadows = new ScrollEdgeShadows(right);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("0.45*,*"), Children = { list, shadows } };
        grid.ColumnDefinitions[0].MinWidth = 210;
        grid.ColumnDefinitions[0].MaxWidth = 380;
        Grid.SetColumn(shadows, 1);
        var content = new Border { Child = grid, BorderBrush = border, BorderThickness = new Thickness(0, 1, 0, 0), Margin = new Thickness(0, 6, 0, 0) };
        DockPanel.SetDock(top, Dock.Top);
        Child = new DockPanel { Margin = new Thickness(12), Children = { top, content } };
        list.SelectionChanged += (_, _) => { if (!rendering) RenderDetail(); };
        filter.SelectionChanged += (_, _) =>
        {
            if (rendering || filter.SelectedItem is not ProjectChoice choice) return;
            project = choice.Id;
            Render();
        };
        refresh.Click += async (_, _) => await RefreshAsync();
        deleteAll.Click += async (_, _) => await DeleteAsync(Shown.Where(row => row.Ended).Select(row => row.Id).ToArray());
        settled.Tick += async (_, _) => await ReadAgainAsync();
        DetachedFromVisualTree += (_, _) => settled.Stop();
        EnableActions();
    }

    /// <param name="chosen">Null for all runs, the empty ID for those without a project.</param>
    internal void SetProject(Guid? chosen)
    {
        project = chosen;
        if (data is not null) Render();
    }

    internal async Task RefreshAsync()
    {
        if (Load is null) return;
        var request = ++requested;
        if (data is null) status.Text = "Reading the history…";
        AgentHistoryData read;
        try { read = await Load(); }
        catch (Exception failure) when (Expected(failure))
        {
            if (request != requested) return;
            data = null;
            Render();
            status.Text = "The history could not be read.";
            return;
        }
        // A later request reads a newer history.
        if (request != requested) return;
        data = read;
        status.Text = read.Warning;
        Render();
    }

    /// <summary>Shows newly reported states now, and reads the history again once they settle: a run may have ended.</summary>
    internal void StatesChanged()
    {
        if (data is null) return;
        if (!busy) Render();
        settled.Stop();
        settled.Start();
    }

    private async Task ReadAgainAsync()
    {
        settled.Stop();
        if (!busy && IsEffectivelyVisible) await RefreshAsync();
    }

    private IReadOnlyList<AgentHistoryRow> Shown => AgentHistory.Filter(rows, project);

    private void Render()
    {
        var selected = (list.SelectedItem as AgentHistoryRow)?.Id;
        rows = data is null ? [] : AgentHistory.Rows(data, AgentStates.Shared.Reported);
        rendering = true;
        var choices = new List<ProjectChoice> { new(null, "All") };
        choices.AddRange(data?.Projects.Projects.Select(item => new ProjectChoice(item.Id, item.Name)) ?? []);
        choices.Add(new(Guid.Empty, "No project"));
        // A project that was deleted meanwhile no longer filters.
        if (data is not null && choices.All(choice => choice.Id != project)) project = null;
        if (filter.ItemsSource is not IEnumerable<ProjectChoice> known || !known.SequenceEqual(choices))
            filter.ItemsSource = choices;
        filter.SelectedItem = choices.FirstOrDefault(choice => choice.Id == project) ?? choices[0];
        var shown = Shown;
        // Replacing equal rows or buttons would take the focus away from the user.
        if (list.ItemsSource is not IReadOnlyList<AgentHistoryRow> old || old.Count != shown.Count ||
            !old.Zip(shown).All(pair => AgentHistory.Same(pair.First, pair.Second)))
        {
            var focused = list.IsKeyboardFocusWithin;
            list.ItemsSource = shown;
            list.SelectedItem = shown.FirstOrDefault(row => row.Id == selected) ?? shown.FirstOrDefault();
            if (list.SelectedItem is AgentHistoryRow row) list.ScrollIntoView(row);
            if (focused) Dispatcher.UIThread.Post(() => list.ContainerFromIndex(list.SelectedIndex)?.Focus(), DispatcherPriority.Loaded);
        }
        rendering = false;
        RenderFolder();
        RenderDetail();
        EnableActions();
    }

    private void RenderFolder()
    {
        var folder = project is { } chosen ? data?.ProjectFolders.GetValueOrDefault(chosen) : null;
        var missing = folder is not null && data!.MissingFolders.Contains(folder);
        var next = (data is null ? null : project, folder, missing);
        if (shownFolder == next) return;
        shownFolder = next;
        folderBar.Children.Clear();
        folderBar.IsVisible = data is not null && project is not null && project != Guid.Empty;
        if (!folderBar.IsVisible || project is not { } id) return;
        var label = WorkspaceStyle.Label(folder is null ? "No project folder" : $"Project folder: {folder}", muted);
        label.Name = "AgentHistoryFolderPath";
        folderBar.Children.Add(label);
        if (missing) folderBar.Children.Add(WorkspaceStyle.Label("This folder is missing", accent));
        var change = WorkspaceButtonStyle.CreateOutline(folder is null ? "Set project folder…" : "Change folder…",
            text, border, "ChangeProjectFolder");
        change.Click += async (_, _) => { if (ChangeFolder is { } handler) await RunAsync(() => handler(id)); };
        folderBar.Children.Add(change);
    }

    private Control Item(AgentHistoryRow row)
    {
        TextBlock Line(string value, IBrush color) => new()
        {
            Text = value, Foreground = color, FontSize = WorkspaceStyle.FontSize,
            TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap
        };
        var title = Line(row.Title, text);
        title.FontWeight = FontWeight.SemiBold;
        var place = row.Project is null ? "" : $" · {ProjectText(row.Project)}";
        var panel = new StackPanel
        {
            Spacing = 1, Margin = new Thickness(0, 3),
            Children =
            {
                title,
                Line(row.State, row.Waiting ? accent : row.Presence == AgentRunPresence.Live ? text : muted),
                Line(row.Folder, muted),
                Line($"{row.Started.ToLocalTime():g}{place}", muted)
            }
        };
        ToolTip.SetTip(panel, $"{row.Title}\n{row.Folder}");
        AutomationProperties.SetName(panel, $"{row.Title}, {row.State}, {row.Folder}");
        return panel;
    }

    private static string ProjectText(AgentHistoryProject item) =>
        item.Suggested ? $"{item.Name} (Suggested by folder)" : item.Name;

    private void RenderDetail()
    {
        if (list.SelectedItem is AgentHistoryRow current && shownDetail is not null && AgentHistory.Same(current, shownDetail)) return;
        shownDetail = list.SelectedItem as AgentHistoryRow;
        detail.Children.Clear();
        if (list.SelectedItem is not AgentHistoryRow row)
        {
            if (data is not null)
                detail.Children.Add(WorkspaceStyle.Label(data.Runs.Count == 0 ? "No agent runs are recorded."
                    : "No runs match this project.", muted));
            return;
        }
        var title = WorkspaceStyle.Label(row.Title, text);
        title.FontWeight = FontWeight.SemiBold;
        detail.Children.Add(title);
        detail.Children.Add(WorkspaceStyle.Label(row.State, row.Waiting ? accent : text));
        detail.Children.Add(WorkspaceStyle.Label(row.Folder, muted));
        detail.Children.Add(WorkspaceStyle.Label(
            $"Started {row.Started.ToLocalTime():g} · Last active {row.LastActive.ToLocalTime():g}", muted));
        if (row.Project is { } member)
            detail.Children.Add(WorkspaceStyle.Label($"Project: {ProjectText(member)}", muted));
        if (row.Note is { } note)
        {
            var explanation = WorkspaceStyle.Label(note, text);
            explanation.Name = "AgentHistoryNote";
            detail.Children.Add(explanation);
        }
        if (row.Presence == AgentRunPresence.Live)
        {
            var go = WorkspaceButtonStyle.CreateOutline("Go to terminal", accent, accent, "GoToRunTerminal");
            WorkspaceButtonStyle.SetIcon(go, WorkspaceIcon.Terminal);
            go.HorizontalAlignment = HorizontalAlignment.Left;
            go.Click += async (_, _) => { if (GoTo is { } handler) await RunAsync(() => handler(row.Id)); };
            detail.Children.Add(go);
        }
        if (row.CanResume)
            foreach (var conversation in row.Conversations)
            {
                var resume = WorkspaceButtonStyle.CreateOutline(row.FolderMissing ? "Resume in another folder…" : "Resume",
                    accent, accent, "ResumeRunConversation");
                WorkspaceButtonStyle.SetIcon(resume, WorkspaceIcon.Resume);
                AutomationProperties.SetName(resume, $"Resume {conversation.Name}");
                resume.Tag = conversation.Id;
                resume.Click += async (_, _) =>
                {
                    if (Resume is { } handler) await RunAsync(() => handler(row, conversation, row.FolderMissing));
                };
                detail.Children.Add(new WrapPanel
                {
                    ItemSpacing = 8, LineSpacing = 4,
                    Children = { resume, WorkspaceStyle.Label(conversation.Name, text) }
                });
            }
        if (row.Ended)
        {
            var delete = WorkspaceButtonStyle.CreateOutline("Delete this run…", text, border, "DeleteRun");
            WorkspaceButtonStyle.SetIcon(delete, WorkspaceIcon.Trash);
            delete.HorizontalAlignment = HorizontalAlignment.Left;
            delete.Margin = new Thickness(0, 8, 0, 0);
            delete.Click += async (_, _) => await DeleteAsync([row.Id]);
            detail.Children.Add(delete);
        }
    }

    private async Task DeleteAsync(IReadOnlyList<Guid> runs)
    {
        if (runs.Count == 0 || Delete is not { } handler) return;
        await RunAsync(() => handler(runs));
        var message = status.Text;
        await RefreshAsync();
        if (!string.IsNullOrEmpty(message)) status.Text = message;
    }

    private async Task RunAsync(Func<Task<string>> action)
    {
        if (busy) return;
        busy = true;
        status.Text = "";
        EnableActions();
        try { status.Text = await action(); }
        catch (Exception failure) when (Expected(failure)) { status.Text = "The action failed. Try again."; }
        finally { busy = false; EnableActions(); }
    }

    private void EnableActions()
    {
        list.IsEnabled = filter.IsEnabled = refresh.IsEnabled = detail.IsEnabled = folderBar.IsEnabled = !busy;
        deleteAll.IsEnabled = !busy && Shown.Any(row => row.Ended);
    }

    private static bool Expected(Exception failure) => AgentHistorySource.Expected(failure) || failure is DbException;
}
