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

internal sealed partial class AssistantPanel : DockPanel
{
    private enum Page { Ask, Activity, Attention, Memory }
    private readonly TerminalWindow owner;
    private readonly AssistantService service = AssistantService.Shared;
    private readonly IBrush text, muted, accent, border, alert;
    private readonly ComboBox projects = new() { Name = "AssistantProject", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox period = new() { Name = "AssistantPeriod", ItemsSource = new[]
        { "12 hours", "Today", "24 hours", "7 days", "30 days", "Since review" }, SelectedIndex = 0 };
    private readonly TextBox question = new() { Name = "AssistantQuestion", Watermark = "Ask AL…", MaxLength = 2000,
        TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, MinHeight = 38, MaxHeight = 94 };
    private readonly TextBox search = new() { Name = "AssistantSearch", Watermark = "Search history…", MaxLength = 256 };
    private readonly Dictionary<Page, Button> tabs = [];
    private readonly StackPanel prompt = new() { Spacing = 5 };
    private readonly WrapPanel suggestion = new() { IsVisible = false };
    private readonly TextBlock reason;
    private ActivityItem? suggested;
    private readonly ListBox list = new() { Name = "AssistantSources", Background = Brushes.Transparent, BorderThickness = default };
    private readonly TextBlock summary, status;
    private readonly SelectableTextBlock response;
    private readonly ScrollViewer answerScroll;
    private readonly Button ask, more, read, handoff, remember, mic, setup, refresh;
    private readonly AskVoiceButton voiceButton;
    private readonly DispatcherTimer debounce = new() { Interval = TimeSpan.FromMilliseconds(275) };
    private readonly List<ActivityItem> displayed = [];
    private readonly Dictionary<(Guid Project, string Key), string> citations = [];
    private readonly CheckBox notes = new() { Content = "Include saved decisions" };
    private bool initializing, connected, showingAnswer, dirty, refreshing;
    private Page page;
    private ActivityQuery? query;
    private ActivityPage? result;
    private CancellationTokenSource? loading, request;
    private string? previousQuestion;

    internal AssistantPanel(TerminalWindow owner, IBrush text, IBrush muted, IBrush accent, IBrush border, IBrush alert)
    {
        this.owner = owner;
        (this.text, this.muted, this.accent, this.border, this.alert) = (text, muted, accent, border, alert);
        Name = "AssistantPanel";
        Margin = new Thickness(8, 6, 8, 8);
        summary = Label("", muted);
        status = Label("", muted);
        status.Name = "AssistantStatus";
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        AutomationProperties.SetLiveSetting(recordingState, AutomationLiveSetting.Polite);
        response = new SelectableTextBlock { Name = "AssistantResponse", TextWrapping = TextWrapping.Wrap,
            Foreground = text, FontSize = WorkspaceStyle.FontSize };
        answerScroll = new ScrollViewer { Content = response, MaxHeight = 235, IsVisible = false };
        foreach (var target in Enum.GetValues<Page>())
        {
            var tab = Button(target.ToString(), () => { Select(target); return Task.CompletedTask; }, "Assistant" + target);
            tabs.Add(target, tab);
            nav.Children.Add(tab);
        }
        var config = Button("Settings", owner.ConfigureAssistantAsync, "AssistantConfigure");
        refresh = Button("Refresh", RefreshSourcesAsync, "AssistantRefresh");
        var popOut = Button("Float", () => { owner.FloatAssistant(); return Task.CompletedTask; }, "AssistantFloat");
        reason = Label("", muted);
        suggestion.Children.Add(Button("View waiting pane", () =>
        {
            if (suggested is { } item && service.StillWaiting(item)) Open(item);
            return Task.CompletedTask;
        }, "AssistantWaiting"));
        suggestion.Children.Add(Button("Snooze 30m", () => Silence(false), "AssistantSnooze"));
        suggestion.Children.Add(Button("Mute project", () => Silence(true), "AssistantMute"));
        var filters = new DockPanel();
        SetDock(period, Dock.Right);
        filters.Children.Add(period);
        filters.Children.Add(projects);
        actions.Children.AddRange([refresh, config, popOut]);
        more = Button("More", () => LoadAsync(true), "AssistantMore");
        read = Button("Mark reviewed", MarkReadAsync, "AssistantMarkRead");
        handoff = Button("Handoff…", HandoffAsync, "AssistantHandoff");
        remember = Button("Save decision…", RememberAsync, "AssistantRemember");
        actions.Children.Add(more);
        actions.Children.Add(read);
        actions.Children.Add(handoff);
        actions.Children.Add(remember);
        setup = Button("Choose projects…", owner.ConfigureAssistantAsync, "AssistantSetup");
        setup.HorizontalAlignment = HorizontalAlignment.Left;
        var top = new StackPanel { Spacing = 5, Children =
        {
            BuildQuickHeader(alert), nav, filters, search, actions, summary, setup, reason, suggestion,
            quickPrompts, lastPrompt, answerScroll, quickSources
        } };
        SetDock(top, Dock.Top);
        thinking = new BusyIndicator(accent, status) { Name = "QuickAskProgress" };
        var footer = new StackPanel { Spacing = 4, Children = { thinking, prompt } };
        SetDock(footer, Dock.Bottom);
        ask = Button("Ask", AskAsync, "AssistantSubmit");
        ask.Foreground = accent;
        mic = Button("STT", ToggleMicrophoneAsync, "AssistantVoice");
        voiceButton = new AskVoiceButton(mic, activation, text, alert);
        editor.Children.Add(question);
        editor.Children.Add(focusCue);
        focusCue.BorderBrush = accent;
        question.GotFocus += (_, _) => HighlightQuestion();
        ConfigureVoiceButton();
        recordingState.Foreground = muted;
        recordingState.Margin = new Thickness(0, 0, 8, 0);
        clock.Foreground = muted;
        elapsed.Tick += (_, _) => TickRecording();
        voiceStrip.Children.AddRange([recordingState, level, clock]);
        prompt.Children.Add(voiceStrip);
        prompt.Children.Add(editor);
        prompt.Children.Add(new WrapPanel { Children = { ask, voiceButton, notes, followUp } });
        BuildQuickActions();
        list.ItemTemplate = new FuncDataTemplate<ActivityItem>((item, _) => item is null ? new TextBlock() : Row(item));
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        list.Tapped += (_, e) =>
        {
            if ((e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(true)?.DataContext is ActivityItem item) Open(item);
        };
        list.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && list.SelectedItem is ActivityItem item) { e.Handled = true; Open(item); }
        };
        Children.Add(top);
        Children.Add(footer);
        Children.Add(list);
        AutomationProperties.SetName(question, "Ask AL");
        AutomationProperties.SetName(projects, "Project scope");
        AutomationProperties.SetName(period, "Time range");
        question.AddHandler(KeyDownEvent, SubmitKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        projects.SelectionChanged += (_, _) => ChangeFilters();
        period.SelectionChanged += (_, _) => ChangeFilters();
        search.TextChanged += (_, _) => { debounce.Stop(); debounce.Start(); };
        debounce.Tick += (_, _) => { debounce.Stop(); ChangeFilters(); };
        LayoutUpdated += (_, _) =>
        {
            if (request is not null || unread is not null) SyncLauncher();
            if (!IsEffectivelyVisible)
            {
                if (recording is not null) CancelPending();
            }
            if (recording is not null && AlDialogHost.For(owner).IsOpen) CancelPending();
            if (dirty && connected && IsEffectivelyVisible && !showingAnswer && request is null && recording is null) Reload();
        };
    }

    private Button Button(string label, Func<Task> click, string name)
    {
        var control = WorkspaceButtonStyle.CreateOutline(label, text, border, name);
        control.Margin = new Thickness(0, 0, 3, 2);
        control.Click += (_, _) => _ = UiCommand.RunAsync(click, label);
        return control;
    }

    private static TextBlock Label(string value, IBrush color) => new()
    {
        Text = value, Foreground = color, TextWrapping = TextWrapping.Wrap, FontSize = WorkspaceStyle.FontSize
    };

    private Control Row(ActivityItem item)
    {
        var id = citations.GetValueOrDefault((item.ProjectId, item.Key));
        var header = $"{(id is null ? "" : $"[{id}] ")}{AssistantEvidence.Project(service.Options, item.ProjectId)} · {AssistantEvidence.When(item)}";
        var title = item.Title;
        var details = Label(item.Detail, muted);
        details.MaxLines = 2;
        details.TextTrimming = TextTrimming.CharacterEllipsis;
        details.IsVisible = item.Detail.Length > 0;
        var row = new StackPanel { Spacing = 2, Margin = new Thickness(0, 3),
            Children = { Label(header, accent), Label(title, text), details } };
        AutomationProperties.SetName(row, header + " " + title);
        return row;
    }

    private void Open(ActivityItem item) =>
        _ = UiCommand.RunAsync(() => owner.ShowAssistantItemAsync(item), "Open source");

    internal void Connect()
    {
        connected = true;
        service.Changed += Changed;
        service.ScopeChanged += ResetScope;
        owner.Deactivated += Deactivated;
        ResetScope();
        Select(Page.Ask);
    }

    internal void Disconnect()
    {
        connected = false;
        service.Changed -= Changed;
        service.ScopeChanged -= ResetScope;
        owner.Deactivated -= Deactivated;
        thinking.Clear();
        debounce.Stop();
        loading?.Cancel();
        CancelPending();
    }

    private void ResetScope()
    {
        initializing = true;
        CancelPending();
        loading?.Cancel();
        ClearAnswer();
        question.Text = search.Text = "";
        projects.ItemsSource = new[] { new MemoryProject(Guid.Empty, "All projects", null, null) }.Concat(service.Options.Projects).ToArray();
        projects.SelectedIndex = 0;
        notes.IsChecked = false;
        initializing = false;
        ShowRows([]);
        UpdateSuggestion();
    }

    private Guid[] Selection => projects.SelectedItem is MemoryProject project && project.Id != Guid.Empty
        ? [project.Id] : service.Options.Ids;

    internal void FocusQuestion()
    {
        if (recording is null) Select(Page.Ask);
        question.Focus();
    }

    private void ClearAnswer()
    {
        unread = null;
        SyncLauncher();
        showingAnswer = false;
        answerScroll.IsVisible = false;
        previousQuestion = null;
        followUp.IsVisible = false;
        followUp.IsChecked = false;
        SyncQuickView();
        response.Text = null;
        citations.Clear();
        status.Text = "";
        query = null;
        result = null;
        more.IsVisible = read.IsVisible = handoff.IsVisible = false;
    }

    private void Select(Page target)
    {
        if (target != page)
        {
            CancelPending();
            ClearAnswer();
            page = target;
            ShowRows([]);
        }
        foreach (var (name, button) in tabs) button.Foreground = name == page ? accent : text;
        prompt.IsVisible = page == Page.Ask;
        search.IsVisible = page is Page.Activity or Page.Memory;
        period.IsVisible = page != Page.Memory;
        remember.IsVisible = page is Page.Activity or Page.Memory;
        UpdateSuggestion();
        if (!showingAnswer) Reload();
    }

    private Task Silence(bool mute)
    {
        if (suggested is { } item) service.Silence(item.ProjectId, mute);
        return Task.CompletedTask;
    }

    private void UpdateSuggestion()
    {
        suggested = page == Page.Ask && service.Options.Suggestions && !showingAnswer && request is null
            ? service.Suggestions.Next(service.Waiting.Where(service.StillWaiting), Selection, DateTimeOffset.Now)
            : null;
        reason.IsVisible = suggestion.IsVisible = suggested is not null;
        reason.Text = suggested is { } item ? $"{AssistantEvidence.Project(service.Options, item.ProjectId)} · {item.Title}" : "";
    }

    private void ChangeFilters()
    {
        if (initializing || !connected) return;
        CancelPending();
        ClearAnswer();
        ShowRows([]);
        UpdateSuggestion();
        Reload();
    }

    private void Changed()
    {
        UpdateSuggestion();
        if (displayed.Count > 50 || showingAnswer || request is not null || recording is not null)
        {
            if (displayed.Count <= 50) dirty = true;
            return;
        }
        Reload(quiet: true);
    }

    private void Reload(bool quiet = false)
    {
        dirty = true;
        if (!connected || !IsEffectivelyVisible) return;
        dirty = false;
        _ = UiCommand.RunAsync(() => LoadAsync(false, quiet), "AL activity");
    }

    private async Task RefreshSourcesAsync()
    {
        if (recording is not null || request is not null || !refresh.IsEnabled) return;
        loading?.Cancel();
        ClearAnswer();
        refreshing = true;
        refresh.IsEnabled = false;
        try
        {
            using (OperationButtonState.Begin(refresh, "Refreshing…"))
                await service.RefreshAsync(true);
            if (connected && recording is null && request is null) Reload(quiet: true);
        }
        finally
        {
            refreshing = false;
            refresh.IsEnabled = recording is null && request is null;
        }
    }
}
