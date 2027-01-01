using System.Data.Common;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace AL.Desktop;

/// <summary>The recorded agent runs and what can be done with the selected one. It reads and starts nothing itself.</summary>
internal sealed class AgentHistoryView : ToolPage
{
    private sealed record ProjectChoice(Guid? Id, string Label)
    {
        public override string ToString() => Label;
    }

    private const string Retention = "AL keeps these records for 90 days. Deleting removes only AL’s record, not the " +
        "conversation in the CLI. No conversation text is stored.";

    private readonly TextBox searchBox = new() { Name = "AgentHistorySearch", Watermark = "Search runs", Width = 150 };
    private readonly ListBox list = new() { Name = "AgentHistoryList", Background = Brushes.Transparent };
    private readonly ComboBox filter = new() { Name = "AgentHistoryProject", MinWidth = 150, MaxWidth = 260 };
    private readonly StackPanel detail = new() { Spacing = 8, Margin = new Thickness(16, 0, 0, 0) };
    private readonly WrapPanel folderBar = new() { Name = "AgentHistoryFolder", ItemSpacing = 8, LineSpacing = 4, Margin = new Thickness(0, 0, 0, 6) };
    private readonly TextBlock status;
    private readonly Button refresh;
    private readonly Button deleteAll;
    private readonly Button startAgent;
    private readonly EmptyState noRuns;
    private readonly EmptyState noMatch;
    private readonly IBrush text;
    private readonly IBrush muted;
    private readonly IBrush accent;
    private readonly IBrush border;
    private readonly IBrush warning;
    private readonly AgentStateBrushes marks;
    private readonly AgentStates states;
    private AgentHistoryData? data;
    private IReadOnlyList<AgentHistoryRow> rows = [];
    private Guid? project;
    private string query = "";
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

    /// <param name="startAgent">The main action of the page.</param>
    /// <param name="startFirstAgent">The same action, for the page without runs.</param>
    internal AgentHistoryView(IBrush text, IBrush muted, IBrush accent, IBrush border, IBrush background,
        IBrush warning, AgentStateBrushes marks, Button startAgent, Button startFirstAgent, AgentStates states)
        : base("Agent history", "Agents that AL started with an account in the last 90 days.", text, muted, Retention)
    {
        this.startAgent = startAgent;
        this.text = text;
        this.muted = muted;
        this.accent = accent;
        this.border = border;
        this.warning = warning;
        this.marks = marks;
        this.states = states;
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
        AutomationProperties.SetName(searchBox, "Search runs");
        searchBox.KeyDown += (_, e) => { if (e.Key == Key.Escape && TryClearSearch()) e.Handled = true; };
        refresh = WorkspaceButtonStyle.CreateOutline("Refresh", text, border, "RefreshAgentHistory");
        WorkspaceButtonStyle.SetIcon(refresh, WorkspaceIcon.Refresh);
        deleteAll = WorkspaceButtonStyle.CreateOutline("Delete ended runs…", text, border, "DeleteEndedRuns");
        WorkspaceButtonStyle.SetIcon(deleteAll, WorkspaceIcon.Trash);
        var choice = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 6,
            Children = { WorkspaceStyle.Label("Project", text), filter }
        };
        var tools = new WrapPanel { ItemSpacing = 8, LineSpacing = 4, Children = { searchBox, choice, refresh, deleteAll } };
        var toolbar = new StackPanel { Spacing = 4, Children = { tools, folderBar, status } };
        noRuns = new EmptyState(WorkspaceIcon.History, "No agent runs are recorded.", startFirstAgent, muted);
        var clear = WorkspaceButtonStyle.CreateOutline("Clear filter", text, border, "ClearAgentHistoryFilter");
        clear.Click += (_, _) => ClearFilter();
        noMatch = new EmptyState(WorkspaceIcon.Search, "", clear, muted);
        SetBody(detail, startAgent, toolbar, list);
        list.SelectionChanged += (_, _) => { if (!rendering) RenderDetail(); };
        filter.SelectionChanged += (_, _) =>
        {
            if (rendering || filter.SelectedItem is not ProjectChoice choice) return;
            project = choice.Id;
            Render();
        };
        searchBox.TextChanged += (_, _) =>
        {
            if (query == (searchBox.Text ?? "")) return;
            query = searchBox.Text ?? "";
            ShowRows();
        };
        refresh.Click += async (_, _) => await RefreshAsync();
        deleteAll.Click += async (_, _) => await DeleteAsync(Shown.Where(row => row.Ended).Select(row => row.Id).ToArray());
        settled.Tick += async (_, _) => await ReadAgainAsync();
        DetachedFromVisualTree += (_, _) => settled.Stop();
        EnableActions();
    }

    /// <summary>Escape empties the search before it leaves the page. False when it is empty already.</summary>
    internal bool TryClearSearch()
    {
        if (string.IsNullOrEmpty(searchBox.Text)) return false;
        searchBox.Text = "";
        return true;
    }

    private void ClearFilter()
    {
        query = "";
        searchBox.Text = "";
        SetProject(null);
    }

    /// <param name="chosen">Null for all runs, the empty ID for those without a project.</param>
    internal void SetProject(Guid? chosen)
    {
        project = chosen;
        if (data is not null) Render();
    }

    internal bool FocusRecord(Guid run, Guid profile)
    {
        if (TryClearSearch())
        {
            query = "";
            ShowRows();
        }
        var record = list.Items.OfType<AgentHistoryRow>().FirstOrDefault(row => row.Id == run && row.ProfileId == profile);
        list.SelectedItem = record;
        if (record is null) return false;
        list.ScrollIntoView(record);
        list.Focus();
        return true;
    }

    internal async Task RefreshAsync()
    {
        if (Load is null) return;
        var request = ++requested;
        using var activity = Activity.Begin(data is null ? "Loading agent history…" : "Refreshing agent history…");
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

    private IReadOnlyList<AgentHistoryRow> Shown => AgentHistory.Search(AgentHistory.Filter(rows, project), query);

    private void Render()
    {
        rows = data is null ? [] : AgentHistory.Rows(data, states.Reported);
        rendering = true;
        var choices = new List<ProjectChoice> { new(null, "All") };
        choices.AddRange(data?.Projects.Projects.Select(item => new ProjectChoice(item.Id, item.Name)) ?? []);
        choices.Add(new(Guid.Empty, "No project"));
        // A project that was deleted meanwhile no longer filters.
        if (data is not null && choices.All(choice => choice.Id != project)) project = null;
        if (filter.ItemsSource is not IEnumerable<ProjectChoice> known || !known.SequenceEqual(choices))
            filter.ItemsSource = choices;
        filter.SelectedItem = choices.FirstOrDefault(choice => choice.Id == project) ?? choices[0];
        rendering = false;
        ShowRows();
        RenderFolder();
    }

    // Searching lists the rows that are already built.
    private void ShowRows()
    {
        var selected = (list.SelectedItem as AgentHistoryRow)?.Id;
        rendering = true;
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
        RenderDetail();
        ShowEmptyState(shown.Count);
        EnableActions();
    }

    // Without an answer of the store the page says so in its status, not that there are no runs.
    private void ShowEmptyState(int shown)
    {
        if (data is null || shown > 0)
        {
            ShowEmpty(null);
            return;
        }
        noMatch.Sentence = query.Trim().Length > 0 ? "No runs match the search." : "No runs match this project.";
        ShowEmpty(data.Runs.Count == 0 ? noRuns : noMatch);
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
        if (missing) folderBar.Children.Add(WorkspaceStyle.Label("This folder is missing", warning));
        var change = WorkspaceButtonStyle.CreateOutline(folder is null ? "Set project folder…" : "Change folder…",
            text, border, "ChangeProjectFolder");
        change.Click += async (_, _) => { if (ChangeFolder is { } handler) await RunAsync(change, "Changing folder…", () => handler(id)); };
        folderBar.Children.Add(change);
    }

    private Control Item(AgentHistoryRow row)
    {
        TextBlock Line(string value, IBrush color) => new()
        {
            Text = value, Foreground = color, FontSize = WorkspaceStyle.FontSize,
            TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap
        };
        var title = Line(row.ListTitle, text);
        title.FontWeight = FontWeight.SemiBold;
        // The end of a path tells two folders apart.
        var folder = Line(row.Folder, text);
        folder.TextTrimming = TextTrimming.LeadingCharacterEllipsis;
        var place = row.Project is null ? "" : $" · {ProjectText(row.Project)}";
        var panel = new StackPanel
        {
            Spacing = 1, Margin = new Thickness(0, 3),
            Children = { title, folder, State(row), Line($"{row.Started.ToLocalTime():g}{place}", muted) }
        };
        ToolTip.SetTip(panel, $"{row.ListTitle}\n{row.Folder}");
        AutomationProperties.SetName(panel, $"{row.ListTitle}, {row.State}, {row.Folder}");
        return panel;
    }

    // Each marked state has its own shape and its words, so that colour is never the only sign.
    private Control State(AgentHistoryRow row)
    {
        var label = WorkspaceStyle.Label(row.State, text);
        WorkspaceIcon? shape = row.Mark is { } state ? AgentStateBadge.Shape(state)
            : row.Presence == AgentRunPresence.Live ? WorkspaceIcon.Play : null;
        var color = row.Mark is { } marked ? marks.For(marked) : row.Presence == AgentRunPresence.Live ? text : muted;
        label.Foreground = color;
        if (shape is not { } icon) return label;
        var picture = WorkspaceStyle.Icon(icon);
        picture.SetValue(TextElement.ForegroundProperty, color);
        DockPanel.SetDock(picture, Dock.Left);
        label.Margin = new Thickness(4, 0, 0, 0);
        return new DockPanel { Children = { picture, label } };
    }

    private static string ProjectText(AgentHistoryProject item) =>
        item.Suggested ? $"{item.Name} (Suggested by folder)" : item.Name;

    private void RenderDetail()
    {
        if (list.SelectedItem is AgentHistoryRow current && shownDetail is not null && AgentHistory.Same(current, shownDetail)) return;
        shownDetail = list.SelectedItem as AgentHistoryRow;
        detail.Children.Clear();
        if (list.SelectedItem is not AgentHistoryRow row) return;
        var title = WorkspaceStyle.Label(row.Title, text);
        title.FontWeight = FontWeight.SemiBold;
        detail.Children.Add(title);
        detail.Children.Add(State(row));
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
            go.Click += async (_, _) => { if (GoTo is { } handler) await RunAsync(go, "Opening…", () => handler(row.Id)); };
            detail.Children.Add(go);
        }
        if (row.CanResume)
            foreach (var conversation in row.Conversations)
            {
                var resume = WorkspaceButtonStyle.CreateOutline(row.FolderMissing ? "Resume in another folder…" : "Resume",
                    accent, accent, "ResumeRunConversation");
                WorkspaceButtonStyle.SetIcon(resume, WorkspaceIcon.Resume);
                OperationButtonState.ReserveWidth(resume, "Resuming…");
                AutomationProperties.SetName(resume, $"Resume {conversation.Name}");
                resume.Tag = conversation.Id;
                resume.Click += async (_, _) =>
                {
                    if (Resume is { } handler) await RunAsync(resume, "Resuming…", () => handler(row, conversation, row.FolderMissing));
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
            OperationButtonState.ReserveWidth(delete, "Deleting record…");
            delete.HorizontalAlignment = HorizontalAlignment.Left;
            delete.Margin = new Thickness(0, 8, 0, 0);
            delete.Click += async (_, _) => await DeleteAsync([row.Id], delete);
            detail.Children.Add(delete);
        }
    }

    private async Task DeleteAsync(IReadOnlyList<Guid> runs, Button? button = null)
    {
        if (busy || runs.Count == 0 || Delete is not { } handler) return;
        await RunAsync(button ?? deleteAll, runs.Count == 1 ? "Deleting record…" : "Deleting records…", () => handler(runs));
        var message = status.Text;
        await RefreshAsync();
        if (!string.IsNullOrEmpty(message)) status.Text = message;
    }

    private async Task RunAsync(Button button, string pending, Func<Task<string>> action)
    {
        if (busy) return;
        using var label = OperationButtonState.Begin(button, pending);
        busy = true;
        status.Text = "";
        EnableActions();
        try { status.Text = await action(); }
        catch (Exception failure) when (Expected(failure)) { status.Text = "The action failed. Try again."; }
        finally { busy = false; EnableActions(); }
    }

    private void EnableActions()
    {
        list.IsEnabled = searchBox.IsEnabled = filter.IsEnabled = refresh.IsEnabled = detail.IsEnabled = folderBar.IsEnabled = !busy;
        deleteAll.IsEnabled = !busy && Shown.Any(row => row.Ended);
    }

    private static bool Expected(Exception failure) => AgentHistorySource.Expected(failure) || failure is DbException;
}
