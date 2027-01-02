using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace AL.Desktop;

/// <summary>Ask AL in the dock and in its popup: it lays the views out and connects them to their parts.</summary>
internal sealed class AssistantPanel : DockPanel
{
    private readonly IAskVoiceHost owner;
    private readonly AskPanelActions actions;
    private readonly AssistantService service;
    private readonly AssistantSources sources;
    private readonly AskPrompt prompt;
    private readonly AskAnswerView answer;
    private readonly AssistantPagesView pages;
    private readonly QuickAskView quick;
    private readonly AskVoiceStrip strip;
    private readonly AskVoice voice;
    private readonly AskVoiceGestures gestures;
    private readonly AskFlow flow;
    private readonly GlobalSettingsCommands settingsCommands;
    private readonly TextBlock globalHelp;
    private readonly AskNotices notices;
    private readonly BusyIndicator thinking;
    private readonly StackPanel top, input;
    private readonly TextBlock shortcuts;
    private readonly AskProvider provider;
    private FontFamily terminalFont = new("Consolas");
    private readonly WrapPanel options;
    private bool initializing, connected, dirty, refreshing, floating;
    private string? lastInputTarget;

    internal AssistantPanel(IAskVoiceHost owner, AskPanelActions actions, AssistantSources sources,
        AssistantService service, AgentAccounts accounts, AssistantLook look)
    {
        this.owner = owner;
        this.actions = actions;
        this.service = service;
        this.sources = sources;
        provider = new AskProvider(accounts);
        Name = "AssistantPanel";
        Margin = new Thickness(8, 6, 8, 8);
        answer = new(look);
        thinking = new BusyIndicator(look.Accent, answer.Status) { Name = "QuickAskProgress" };
        prompt = new(look, () => voice!.Recording || owner.ReducedVoiceEffects, AskAsync);
        strip = new(look, prompt, thinking, answer.Status, owner, new(() => connected, () => IsEffectivelyVisible,
            () => CanListen, () => answer.Showing, RecordAsync, () => gestures!.ToggleAsync(), SyncQuickView));
        voice = new(service, strip, () => owner.CreateVoiceSource(), () => gestures!.Held, OnUiThread);
        gestures = new(strip, voice, service,
            update => Dispatcher.UIThread.Post(update, DispatcherPriority.Send));
        gestures.Attach(strip.Microphone);
        notices = new(() => connected, () => IsEffectivelyVisible, () => flow!.Busy, actions.UpdateAskLauncher,
            actions.AssistantFinished, voice.Cue);
        pages = new(look, service, sources, provider.Label, thinking, answer.Status, new(() => connected,
            () => answer.Showing || flow!.Busy, () => answer.Showing || flow!.Busy || voice.Recording, answer.Cite,
            () => flow!.Previous, SyncQuickView, ChangeFilters, Select, RefreshSourcesAsync,
            actions.ConfigureAssistantAsync, SetupProjectsAsync, actions.FloatAssistant, () => Reload()));
        flow = new(service, new AskScreen(prompt, answer, pages, strip, thinking, notices, new(() => connected,
            () => IsEffectivelyVisible && owner.IsActive,
            preview => sources.ReviewAssistantTextAsync(pages.Global ? "Review Global question" : "Review sources for Ask AL",
                preview, "Allow and send"),
            ClearAnswer, SyncQuickView, ReloadIfDirty)), provider.Label) { Provider = provider.AskAsync };
        quick = new(look, new(() => { actions.DismissQuickAsk(); return Task.CompletedTask; },
            actions.OpenAssistantDockAsync, actions.ConfigureAssistantAsync, QuickPromptAsync,
            () => { if (pages.Shown is [var first, ..]) pages.Open(first); return Task.CompletedTask; },
            () => { ClearAnswer(); FocusQuestion(); return Task.CompletedTask; }));

        settingsCommands = new(service, sources, prompt, () =>
            connected && speechEnabled && owner.IsActive && !owner.DialogOpen && pages.Global && IsEffectivelyVisible && !flow.Busy && !voice.Recording);
        globalHelp = AssistantLook.Label("", look.Muted);
        globalHelp.Name = "GlobalHelp";
        top = new StackPanel { Spacing = 5, Children =
        {
            quick.Header, pages.Nav, pages.Filters, pages.Search, pages.Actions, pages.Summary, globalHelp, pages.Setup,
            pages.Reason, pages.Suggestion, quick.Prompts
        } };
        SetDock(top, Dock.Top);
        options = new WrapPanel { Children = { prompt.Notes, prompt.FollowUp } };
        shortcuts = AssistantLook.Label("Enter  Review     Ctrl+Enter  Send     Shift+Enter  New line", look.Muted);
        shortcuts.Name = "AssistantSubmitKeys";
        shortcuts.VerticalAlignment = VerticalAlignment.Center;
        shortcuts.Margin = new Thickness(12, 0, 0, 2);
        SetDock(prompt.Ask, Dock.Right);
        var controls = new DockPanel { Children =
        {
            prompt.Ask, new WrapPanel { Children = { strip.MicrophoneFrame, strip.Guidance, options, shortcuts } }
        } };
        input = new StackPanel { Spacing = 6, Children = { strip.Row, prompt.Editor, prompt.Hint, controls } };
        var footer = new StackPanel { Spacing = 5, Children = { quick.Sources, thinking, input } };
        quick.Sources.Margin = new Thickness(0, 5, 0, 0);
        SetDock(footer, Dock.Bottom);
        Children.Add(top);
        Children.Add(footer);
        Grid.SetRow(pages.Rows, 1);
        Children.Add(new Grid { RowDefinitions = new RowDefinitions("Auto,*"),
            Children = { answer.Scroll, pages.Rows } });
        prompt.Question.LostFocus += (_, _) => LeaveEditor();
        prompt.Question.TextChanged += (_, _) => SyncQuickView();
        prompt.Question.AddHandler(KeyDownEvent, SubmitKey, RoutingStrategies.Tunnel);
        LayoutUpdated += (_, _) => OnLayout();
    }

    /// <summary>A check replaces the provider. It gets only what the sharing policy allowed.</summary>
    internal Func<SharingPolicy.Permit, CancellationToken, Task<AskAnswer>> Answer
    {
        get => flow.Provider;
        set => flow.Provider = value;
    }

    internal Action<AssistantCue, int> PlayCue { get => voice.PlayCue; set => voice.PlayCue = value; }

    internal string InputTarget => voice.Recording ? "Ask AL · Esc to discard" :
        flow.Busy ? "Ask AL · Esc to cancel" : "Ask AL · Esc to return";

    private bool speechEnabled = true;

    internal void SetSpeech(bool enabled)
    {
        if (speechEnabled == enabled) return;
        speechEnabled = enabled;
        strip.MicrophoneFrame.IsVisible = enabled && VoiceProcess.Installed;
        prompt.SetSpeech(enabled);
        if (!enabled)
        {
            gestures.Reset();
            if (settingsCommands.Pending) sources.WithdrawReview();
            voice.Cancel();
        }
        SyncQuickView();
    }

    private bool CanListen => speechEnabled && connected && owner.IsActive && IsEffectivelyVisible && pages.Page == AssistantPage.Ask &&
        !owner.DialogOpen && !voice.Recording && !flow.Busy;

    internal void Connect()
    {
        connected = true;
        service.Changed += Changed;
        service.ScopeChanged += ResetScope;
        owner.Deactivated += Deactivated;
        ResetScope();
        Select(AssistantPage.Ask);
    }

    internal void Disconnect()
    {
        connected = false;
        service.Changed -= Changed;
        service.ScopeChanged -= ResetScope;
        owner.Deactivated -= Deactivated;
        thinking.Clear();
        pages.Stop();
        CancelPending();
        sources.WithdrawReview();
    }

    // A reviewed file excerpt starts a separate draft without voice activation or project evidence.
    internal bool OfferFileDraft(string text, Action leaveFiles)
    {
        if (!connected || !service.Ready || !owner.IsActive || owner.DialogOpen || settingsCommands.Pending ||
            voice.Recording || flow.Busy || !string.IsNullOrEmpty(prompt.Question.Text) ||
            string.IsNullOrWhiteSpace(text) || text.Length > prompt.Question.MaxLength) return false;
        leaveFiles();
        actions.FloatAssistant();
        Select(AssistantPage.Ask);
        pages.UseGlobalScope();
        ClearAnswer();
        prompt.Question.Text = text;
        prompt.Question.CaretIndex = text.Length;
        prompt.ShowResult(prompt.LocalOnly ? prompt.DraftHint : "Draft ready · Review the included text before sharing. Enter to review.");
        prompt.Question.Focus();
        return true;
    }

    internal void FocusQuestion()
    {
        if (!voice.Recording) Select(AssistantPage.Ask);
        prompt.Question.Focus();
    }

    internal void ActivateVoice(bool shortcut, bool opening)
    {
        if (speechEnabled) gestures.Activate(shortcut, opening);
    }
    internal void ReleaseShortcut() => gestures.Release();
    internal void SyncLauncher() => notices.Sync();

    internal bool CancelPending(bool keepAnswer = false)
    {
        gestures.Reset();
        if (!voice.Recording && !flow.Busy) return false;
        voice.Cancel();
        if (!keepAnswer) flow.Cancel();
        return true;
    }

    internal void SetTerminalFont(FontFamily font)
    {
        terminalFont = font;
        if (floating) ApplyEditorLayout();
    }

    private void ApplyEditorLayout()
    {
        answer.SetLayout(floating, terminalFont);
        if (floating) prompt.Question.FontFamily = terminalFont;
        else prompt.Question.ClearValue(TextBox.FontFamilyProperty);
    }

    internal void SetFloating(bool value)
    {
        floating = quick.Header.IsVisible = value;
        ApplyEditorLayout();
        if (value) UpdateProfile();
        pages.Nav.IsVisible = pages.Actions.IsVisible = pages.Rows.IsVisible = pages.Summary.IsVisible = !value;
        if (value && pages.Page != AssistantPage.Ask) Select(AssistantPage.Ask);
        SyncQuickView();
    }

    private static void OnUiThread(Action update)
    {
        if (Dispatcher.UIThread.CheckAccess()) update();
        else Dispatcher.UIThread.Post(update);
    }

    private void UpdateProfile() =>
        quick.Profile.Text = service.Options.Profile is { } profile ? provider.Label(profile) : "Local only";

    private void ResetScope()
    {
        UpdateProfile();
        initializing = true;
        CancelPending();
        sources.WithdrawReview();
        pages.CancelLoad();
        ClearAnswer();
        pages.Search.Text = "";
        pages.ResetProjects();
        prompt.ResetScope(pages.Global, service.Options.Profile is null);
        prompt.Notes.IsChecked = false;
        initializing = false;
        pages.ShowRows([]);
        pages.UpdateSuggestion();
    }

    private void ClearAnswer()
    {
        notices.Forget();
        SyncLauncher();
        answer.Clear();
        flow.Reset();
        prompt.OfferFollowUp(false);
        SyncQuickView();
        pages.Forget();
    }

    private void Select(AssistantPage target)
    {
        if (target != pages.Page)
        {
            CancelPending();
            ClearAnswer();
            pages.Page = target;
            pages.ShowRows([]);
        }
        pages.ShowTabs();
        prompt.SetContext(pages.Global, service.Options.Profile is null);
        SyncQuickView();
        input.IsVisible = pages.Page == AssistantPage.Ask;
        pages.UpdateSuggestion();
        if (!answer.Showing) Reload();
    }

    private void ChangeFilters()
    {
        if (initializing || !connected) return;
        prompt.SetContext(pages.Global, service.Options.Profile is null);
        CancelPending();
        ClearAnswer();
        pages.ShowRows([]);
        pages.UpdateSuggestion();
        Reload();
    }

    private void Changed()
    {
        pages.UpdateSuggestion();
        var shown = pages.Shown.Length;
        if (shown > 50 || answer.Showing || flow.Busy || voice.Recording)
        {
            if (shown <= 50) dirty = true;
            return;
        }
        Reload(quiet: true);
    }

    private void Reload(bool quiet = false)
    {
        dirty = true;
        if (!connected || !IsEffectivelyVisible) return;
        dirty = false;
        _ = UiCommand.RunAsync(() => pages.LoadAsync(false, quiet), "AL activity");
    }

    private void ReloadIfDirty()
    {
        if (connected && !answer.Showing && dirty) Reload();
    }

    private async Task RefreshSourcesAsync()
    {
        if (voice.Recording || flow.Busy || !pages.Refresh.IsEnabled) return;
        pages.CancelLoad();
        ClearAnswer();
        refreshing = true;
        pages.Refresh.IsEnabled = false;
        try
        {
            using (OperationButtonState.Begin(pages.Refresh, "Refreshing…"))
                await service.RefreshAsync(true);
            if (connected && !voice.Recording && !flow.Busy) Reload(quiet: true);
        }
        finally
        {
            refreshing = false;
            pages.Refresh.IsEnabled = !voice.Recording && !flow.Busy;
        }
    }

    private void SyncQuickView()
    {
        if (lastInputTarget != InputTarget)
        {
            lastInputTarget = InputTarget;
            if (connected) actions.UpdateAskInputTarget();
        }
        var (recording, busy) = (voice.Recording, flow.Busy);
        pages.Rows.IsVisible = pages.Summary.IsVisible = !floating && !pages.Global;
        globalHelp.IsVisible = pages.Global && !answer.Showing && !busy;
        globalHelp.Text = speechEnabled ? GlobalSettingsCommands.Help : "Global · No project data attached.";
        quick.Sync(new(floating, answer.Showing, busy, recording, !pages.Global && service.Options.Projects.Length > 0,
            string.IsNullOrWhiteSpace(prompt.Question.Text), pages.Shown));
        var compact = floating && recording && !strip.DecodingFinal;
        VerticalAlignment = compact ? VerticalAlignment.Center : VerticalAlignment.Stretch;
        top.IsVisible = options.IsVisible = !compact;
        thinking.IsVisible = !compact;
        strip.Row.IsVisible = recording;
        strip.Guidance.IsVisible = compact;
        shortcuts.IsVisible = floating && !recording && !busy;
        prompt.SetLayout(floating, compact);
        actions.SetCaptureLayout(compact);
        pages.Refresh.IsEnabled = !pages.Global && !refreshing && !recording && !busy;
        answer.Sync(floating, recording, flow.Previous);
    }

    private async Task SetupProjectsAsync()
    {
        await actions.SetupProjectsAsync();
        if (connected && IsEffectivelyVisible && !owner.DialogOpen && pages.Page == AssistantPage.Ask)
            prompt.Question.Focus();
    }

    private Task AskAsync() => AskAsync(false, AskSubmission.Send);

    private async Task AskAsync(bool waitingOnly, AskSubmission submission = AskSubmission.Default)
    {
        if (!connected) return;
        if (flow.Busy) { flow.Cancel(); return; }
        if (voice.Recording) { voice.Finish(true, submission); return; }
        var question = prompt.Question.Text?.Trim();
        if (string.IsNullOrWhiteSpace(question)) { prompt.ExplainEmpty(); return; }
        if (await settingsCommands.TryRunAsync(question, speechEnabled)) return;
        if (prompt.LocalOnly)
        {
            prompt.ShowResult(service.Options.Projects.Length == 0
                ? "Question not sent. Select an account in Settings for chat or use Set up projects… for local activity."
                : "Question not sent. Select an account in Settings or switch to a project for local activity.");
            prompt.Question.Focus();
            return;
        }
        var decisions = !pages.Global && prompt.Notes.IsChecked == true;
        await flow.AskAsync(new(question, pages.Filter(balanced: true, decisions), prompt.FollowsUp, waitingOnly,
            decisions, Global: pages.Global, Submission: submission));
    }

    private Task QuickPromptAsync(string question, bool waitingOnly)
    {
        if (pages.Global || voice.Recording || flow.Busy || !string.IsNullOrWhiteSpace(prompt.Question.Text))
            return Task.CompletedTask;
        prompt.Question.Text = question;
        prompt.Question.Focus();
        return AskAsync(waitingOnly);
    }

    private async Task RecordAsync(bool handsFree)
    {
        if (!VoiceProcess.Installed || !CanListen) return;
        pages.CancelLoad();
        thinking.Clear();
        prompt.HideFocusCue();
        strip.Holding(null);
        bool send;
        try { send = await voice.RecordAsync(handsFree); }
        finally { if (!voice.Recording) gestures.RecordingEnded(); }
        if (send && connected) await AskAsync(false, voice.Submission);
    }

    private void SubmitKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && CancelPending()) { e.Handled = true; return; }
        if (e.Key != Key.Enter) return;
        if (e.KeyModifiers is not (KeyModifiers.None or KeyModifiers.Control))
        {
            if (voice.Recording)
            {
                e.Handled = true;
                voice.Finish(false);
            }
            return;
        }
        e.Handled = true;
        var submission = e.KeyModifiers == KeyModifiers.Control ? AskSubmission.Send : AskSubmission.Review;
        if (!flow.Busy) _ = UiCommand.RunAsync(() => AskAsync(false, submission), "Ask AL");
    }

    // A pending final transcript must not ask after the person has left the editor.
    private void LeaveEditor()
    {
        gestures.ForgetTap();
        if (!voice.Recording) return;
        voice.Disarm();
        voice.Finish(false);
    }

    private void Deactivated(object? sender, EventArgs e)
    {
        gestures.Reset();
        voice.Disarm();
        voice.Finish(false);
    }

    private void OnLayout()
    {
        if (flow.Busy || notices.Unread) SyncLauncher();
        if (voice.Recording && (!IsEffectivelyVisible || owner.DialogOpen)) CancelPending();
        if (dirty && connected && IsEffectivelyVisible && !answer.Showing && !flow.Busy && !voice.Recording) Reload();
    }
}
