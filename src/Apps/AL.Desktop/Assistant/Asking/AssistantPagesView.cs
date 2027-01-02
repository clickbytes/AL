using AL.Memory;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace AL.Desktop;

/// <summary>The pages of Ask AL: their tabs, filters, actions, waiting hint and list.</summary>
internal sealed class AssistantPagesView
{
    /// <summary>What the pages ask of the panel.</summary>
    /// <param name="Answering">Facts or a question occupy the panel.</param>
    /// <param name="Blocked">No activity is read now.</param>
    internal sealed record Host(Func<bool> Connected, Func<bool> Answering, Func<bool> Blocked,
        Func<ActivityItem, string?> Cite, Func<string?> Question, Action ShownChanged, Action FiltersChanged,
        Action<AssistantPage> Select, Func<Task> Refresh, Func<Task> Settings, Func<Task> SetupProjects, Action Float, Action Reload);

    private readonly AssistantLook look;
    private readonly AssistantService service;
    private readonly ActivityList activity;
    private readonly AssistantSources owner;
    private readonly BusyIndicator thinking;
    private readonly TextBlock status;
    private readonly Host host;
    private static readonly MemoryProject global = new(Guid.Empty, "Global · No project data", null, null);
    private bool switching, offersGlobal, returnToGlobal;
    private readonly ComboBox projects = new()
    {
        Name = "AssistantProject", HorizontalAlignment = HorizontalAlignment.Stretch
    };
    private readonly ComboBox period = new()
    {
        Name = "AssistantPeriod", SelectedIndex = 0,
        ItemsSource = new[] { "12 hours", "Today", "24 hours", "7 days", "30 days", "Since review" }
    };
    private readonly Dictionary<AssistantPage, Button> tabs = [];
    private readonly DispatcherTimer debounce = new() { Interval = TimeSpan.FromMilliseconds(275) };
    private readonly List<ActivityItem> displayed = [];
    private readonly Button more, read, handoff, remember;
    private ActivityItem? suggested;

    internal WrapPanel Nav { get; } = new();
    internal DockPanel Filters { get; } = new();
    internal TextBox Search { get; } = new()
    {
        Name = "AssistantSearch", Watermark = "Search history…", MaxLength = 256
    };
    internal WrapPanel Actions { get; } = new();
    internal TextBlock Summary { get; }
    internal Button Setup { get; }
    internal TextBlock Reason { get; }
    internal WrapPanel Suggestion { get; } = new() { IsVisible = false };
    internal Button Refresh { get; }
    internal ListBox Rows { get; } = new()
    {
        Name = "AssistantSources", Background = Brushes.Transparent, BorderThickness = default
    };
    internal AssistantPage Page { get; set; }
    internal ActivityItem[] Shown => [.. displayed];
    internal bool Global => Page == AssistantPage.Ask && ReferenceEquals(projects.SelectedItem, global);
    internal void UseGlobalScope() => projects.SelectedItem = global;
    internal Guid[] Selection => Global ? [] : projects.SelectedItem is MemoryProject project && project.Id != Guid.Empty
        ? [project.Id] : service.Options.Ids;

    internal AssistantPagesView(AssistantLook look, AssistantService service, AssistantSources owner,
        Func<AskProfile, string> accountName, BusyIndicator thinking, TextBlock status, Host host)
    {
        (this.look, this.service, this.owner, this.thinking) = (look, service, owner, thinking);
        (this.status, this.host) = (status, host);
        activity = new(service, accountName);
        Summary = AssistantLook.Label("", look.Muted);
        foreach (var target in Enum.GetValues<AssistantPage>())
        {
            var tab = look.Button(target.ToString(), () => { host.Select(target); return Task.CompletedTask; },
                "Assistant" + target);
            tabs.Add(target, tab);
            Nav.Children.Add(tab);
        }
        var config = look.Button("Settings", host.Settings, "AssistantConfigure");
        Refresh = look.Button("Refresh", host.Refresh, "AssistantRefresh");
        var popOut = look.Button("Float", () => { host.Float(); return Task.CompletedTask; }, "AssistantFloat");
        Reason = AssistantLook.Label("", look.Muted);
        Suggestion.Children.Add(look.Button("View waiting pane", () =>
        {
            if (suggested is { } item && service.StillWaiting(item)) Open(item);
            return Task.CompletedTask;
        }, "AssistantWaiting"));
        Suggestion.Children.Add(look.Button("Snooze 30m", () => Silence(false), "AssistantSnooze"));
        Suggestion.Children.Add(look.Button("Mute project", () => Silence(true), "AssistantMute"));
        DockPanel.SetDock(period, Dock.Right);
        Filters.Children.Add(period);
        Filters.Children.Add(projects);
        Actions.Children.AddRange([Refresh, config, popOut]);
        more = look.Button("More", () => LoadAsync(true), "AssistantMore");
        read = look.Button("Mark reviewed", MarkReadAsync, "AssistantMarkRead");
        handoff = look.Button("Handoff…", HandoffAsync, "AssistantHandoff");
        remember = look.Button("Save decision…", RememberAsync, "AssistantRemember");
        Actions.Children.Add(more);
        Actions.Children.Add(read);
        Actions.Children.Add(handoff);
        Actions.Children.Add(remember);
        Setup = look.Button("Set up projects…", host.SetupProjects, "AssistantSetup");
        Setup.HorizontalAlignment = HorizontalAlignment.Left;
        Rows.ItemTemplate = new FuncDataTemplate<ActivityItem>((item, _) => item is null ? new TextBlock() : Row(item));
        ScrollViewer.SetHorizontalScrollBarVisibility(Rows, ScrollBarVisibility.Disabled);
        Rows.Tapped += (_, e) =>
        {
            var row = (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(true);
            if (row?.DataContext is ActivityItem item) Open(item);
        };
        Rows.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && Rows.SelectedItem is ActivityItem item) { e.Handled = true; Open(item); }
        };
        AutomationProperties.SetName(projects, "Project scope");
        AutomationProperties.SetName(period, "Time range");
        projects.SelectionChanged += (_, _) =>
        {
            if (switching) return;
            period.IsVisible = !Global && Page != AssistantPage.Memory;
            host.FiltersChanged();
        };
        period.SelectionChanged += (_, _) => host.FiltersChanged();
        // Resetting the scope can post TextChanged after the Ask editor has started recording.
        // A hidden activity search must never cancel an unrelated recording or question.
        Search.TextChanged += (_, _) =>
        {
            debounce.Stop();
            if (Search.IsVisible) debounce.Start();
        };
        debounce.Tick += (_, _) =>
        {
            debounce.Stop();
            if (Search.IsVisible) host.FiltersChanged();
        };
    }

    internal ActivityQuery Filter(bool balanced = false, bool includeDecisions = false) => ActivityList.Filter(Page,
        Selection, period.SelectedIndex, Search.IsVisible ? Search.Text?.Trim() ?? "" : "", balanced, includeDecisions);

    internal void ResetProjects()
    {
        returnToGlobal = Global && projects.ItemCount > 1;
        PopulateScope(null);
    }

    private void PopulateScope(MemoryProject? selected)
    {
        switching = true;
        offersGlobal = Page == AssistantPage.Ask;
        var enabled = service.Options.Projects;
        Setup.IsVisible = enabled.Length == 0;
        Filters.IsVisible = offersGlobal || enabled.Length != 0;
        var scopes = new List<MemoryProject>();
        if (enabled.Length != 0)
        {
            scopes.Add(new(Guid.Empty, "All enabled projects", null, null));
            scopes.AddRange(enabled);
        }
        if (offersGlobal) scopes.Add(global);
        projects.ItemsSource = scopes;
        projects.SelectedIndex = offersGlobal && returnToGlobal ? scopes.Count - 1
            : selected is not null && scopes.Contains(selected) ? scopes.IndexOf(selected) : scopes.Count > 0 ? 0 : -1;
        period.IsVisible = !Global && Page != AssistantPage.Memory;
        switching = false;
    }

    /// <summary>Marks the tab of the page and shows the controls that belong to it.</summary>
    internal void ShowTabs()
    {
        debounce.Stop();
        foreach (var (page, button) in tabs) button.Foreground = page == Page ? look.Accent : look.Text;
        Search.IsVisible = Page is AssistantPage.Activity or AssistantPage.Memory;
        if (offersGlobal != (Page == AssistantPage.Ask))
        {
            if (offersGlobal) returnToGlobal = ReferenceEquals(projects.SelectedItem, global);
            PopulateScope(projects.SelectedItem as MemoryProject);
        }
        period.IsVisible = !Global && Page != AssistantPage.Memory;
        remember.IsVisible = Page is AssistantPage.Activity or AssistantPage.Memory;
    }

    internal void ShowRows(IEnumerable<ActivityItem> rows)
    {
        displayed.Clear();
        displayed.AddRange(rows);
        Rows.ItemsSource = displayed.ToArray();
        host.ShownChanged();
    }

    internal void OfferHandoff(bool offer) => handoff.IsVisible = offer;

    /// <summary>Forgets the pages that were read and hides the actions on them.</summary>
    internal void Forget()
    {
        activity.Forget();
        more.IsVisible = read.IsVisible = handoff.IsVisible = false;
    }

    internal void CancelLoad() => activity.Cancel();

    internal void Stop()
    {
        debounce.Stop();
        activity.Cancel();
    }

    internal void UpdateSuggestion()
    {
        suggested = !Global && Page == AssistantPage.Ask && service.Options.Suggestions && !host.Answering()
            ? service.Suggestions.Next(service.Waiting.Where(service.StillWaiting), Selection, DateTimeOffset.Now)
            : null;
        Reason.IsVisible = Suggestion.IsVisible = suggested is not null;
        Reason.Text = suggested is { } item
            ? $"{AssistantEvidence.Project(service.Options, item.ProjectId)} · {item.Title}" : "";
    }

    internal async Task LoadAsync(bool append, bool quiet = false)
    {
        activity.Cancel();
        if (host.Blocked()) return;
        host.ShownChanged();
        remember.IsEnabled = !Setup.IsVisible;
        more.IsVisible = read.IsVisible = handoff.IsVisible = false;
        if (Global) return;
        var listing = await activity.LoadAsync(Page, append, Shown, () => Filter(),
            caption => quiet ? null : thinking.Begin(caption));
        if (listing is null) return;
        if (listing.Summary is { } summary) Summary.Text = summary;
        if (listing.Rows is { } rows)
        {
            ShowRows(rows);
            more.IsVisible = listing.More;
            read.IsVisible = listing.MarkRead;
            handoff.IsVisible = rows.Length > 0;
        }
        status.Text = listing.Status;
    }

    internal void Open(ActivityItem item) =>
        _ = UiCommand.RunAsync(() => owner.ShowAssistantItemAsync(item), "Open source");

    private Control Row(ActivityItem item)
    {
        var id = host.Cite(item);
        var project = AssistantEvidence.Project(service.Options, item.ProjectId);
        var header = $"{(id is null ? "" : $"[{id}] ")}{project} · {AssistantEvidence.When(item)}";
        var title = item.Title;
        var details = AssistantLook.Label(item.Detail, look.Muted);
        details.MaxLines = 2;
        details.TextTrimming = TextTrimming.CharacterEllipsis;
        details.IsVisible = item.Detail.Length > 0;
        var row = new StackPanel { Spacing = 2, Margin = new Thickness(0, 3), Children =
            { AssistantLook.Label(header, look.Accent), AssistantLook.Label(title, look.Text), details } };
        AutomationProperties.SetName(row, header + " " + title);
        return row;
    }

    private Task Silence(bool mute)
    {
        if (suggested is { } item) service.Silence(item.ProjectId, mute);
        return Task.CompletedTask;
    }

    private async Task MarkReadAsync()
    {
        if (await activity.MarkReadAsync(displayed.Count,
            text => owner.ReviewAssistantTextAsync("Mark as reviewed", text, "Mark reviewed"),
            () => thinking.Begin("Marking reviewed…"))) host.Reload();
    }

    private async Task RememberAsync()
    {
        var options = service.Options;
        var revision = service.Revision;
        if (options.Projects.Length == 0) return;
        var draft = await DecisionDialog.ShowAsync(owner.Dialogs, options.Projects, projects.SelectedIndex - 1, Shown,
            look.Muted);
        if (draft is null || revision != service.Revision) return;
        using var saving = thinking.Begin("Saving decision…");
        var result = await activity.SaveDecisionAsync(draft, revision);
        if (result == DecisionResult.SourceUnavailable)
            status.Text = "The selected source is unavailable. No decision was saved.";
        if (result != DecisionResult.Saved || !host.Connected()) return;
        owner.DecisionSaved();
        projects.SelectedIndex = Array.IndexOf(options.Projects, draft.Project) + 1;
        Search.Text = "";
        host.Reload();
    }

    private async Task HandoffAsync()
    {
        if (displayed.Count == 0) return;
        var revision = service.Revision;
        var draft = ActivityList.Handoff(displayed, host.Question(), service.Options);
        var text = await HandoffDialog.ShowAsync(owner.Dialogs, draft, look.Muted);
        if (text is not null && await service.StillAllowedAsync(revision, default) && !string.IsNullOrWhiteSpace(text))
            await owner.AssistantHandoffAsync(text, revision);
    }
}
