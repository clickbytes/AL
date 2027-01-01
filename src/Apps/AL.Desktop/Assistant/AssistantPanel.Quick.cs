using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed partial class AssistantPanel
{
    private readonly WrapPanel nav = new(), actions = new();
    private readonly DockPanel quickHeader = new() { IsVisible = false };
    private readonly Border focusCue = new()
    {
        Name = "AskInputFocus", BorderThickness = new Thickness(2), IsHitTestVisible = false, IsVisible = false
    };
    private int focusRevision;
    private readonly WrapPanel quickPrompts = new() { IsVisible = false };
    private readonly WrapPanel quickSources = new() { IsVisible = false };
    private readonly TextBlock lastPrompt = new()
    {
        Name = "AssistantLastQuestion", TextWrapping = TextWrapping.Wrap, MaxLines = 2,
        TextTrimming = TextTrimming.CharacterEllipsis, IsVisible = false
    };
    private readonly CheckBox followUp = new()
    {
        Name = "AssistantFollowUp", Content = "Follow up", IsVisible = false, Margin = new Thickness(8, 0, 0, 0)
    };
    private Button firstSource = null!, sources = null!, startOver = null!;
    private readonly BusyIndicator thinking;
    private VoiceMeter level = null!;
    private bool floating;
    internal string InputTarget => recording is not null ? "Ask AL · Esc to discard" :
        request is not null ? "Ask AL · Esc to cancel" : "Ask AL · Esc to return";
    private string? lastInputTarget;

    private void HighlightQuestion()
    {
        if (recording is not null || owner.ReducedVoiceEffects) return;
        var current = ++focusRevision;
        focusCue.IsVisible = true;
        Avalonia.Threading.DispatcherTimer.RunOnce(() =>
        {
            if (focusRevision == current) focusCue.IsVisible = false;
        }, TimeSpan.FromMilliseconds(180));
    }

    private DockPanel BuildQuickHeader(IBrush alert)
    {
        var close = Button("×", () => { owner.DismissQuickAsk(); return Task.CompletedTask; }, "QuickAskClose");
        AutomationProperties.SetName(close, "Close Ask AL");
        ToolTip.SetTip(close, "Close Ask AL · Esc");
        var dock = Button("Panel", owner.OpenAssistantDockAsync, "QuickAskDock");
        ToolTip.SetTip(dock, "Move to the right dock");
        var configure = Button("Settings", owner.ConfigureAssistantAsync, "QuickAskSettings");
        var heading = Label("Ask AL", accent);
        heading.VerticalAlignment = VerticalAlignment.Center;
        heading.FontWeight = FontWeight.SemiBold;
        heading.FontSize = 15;
        foreach (var control in new[] { close, dock, configure })
        {
            SetDock(control, Dock.Right);
            quickHeader.Children.Add(control);
        }
        level = new VoiceMeter(alert) { Name = "QuickAskMeter", IsVisible = false, Margin = new Thickness(0, 0, 6, 0) };
        quickHeader.Children.Add(heading);
        return quickHeader;
    }

    private void BuildQuickActions()
    {
        lastPrompt.Foreground = muted;
        var polish = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "pl";
        quickPrompts.Children.Add(Button("What changed?", () => QuickPromptAsync(polish
            ? "Co zmieniło się w wybranych projektach?" : "What changed in the selected projects?"), "QuickAskChanges"));
        quickPrompts.Children.Add(Button("What's waiting?", () => QuickPromptAsync(polish
            ? "Co czeka teraz na moją reakcję?" : "What needs my attention right now?", true), "QuickAskWaiting"));
        firstSource = Button("Open source", () =>
        {
            if (displayed.Count > 0) Open(displayed[0]);
            return Task.CompletedTask;
        }, "QuickAskOpen");
        sources = Button("Sources", owner.OpenAssistantDockAsync, "QuickAskSources");
        startOver = Button("New question", () =>
        {
            ClearAnswer();
            FocusQuestion();
            return Task.CompletedTask;
        }, "QuickAskNew");
        quickSources.Children.AddRange([firstSource, sources, startOver]);
        ToolTip.SetTip(followUp, "Include your preceding question with the next request.");
        followUp.IsCheckedChanged += (_, _) =>
            question.Watermark = followUp.IsChecked == true ? "Ask a follow-up…" : "Ask AL…";
        question.TextChanged += (_, _) => SyncQuickView();
    }

    private Task QuickPromptAsync(string promptText, bool waitingOnly = false)
    {
        if (recording is not null || request is not null || !string.IsNullOrWhiteSpace(question.Text))
            return Task.CompletedTask;
        question.Text = promptText;
        question.Focus();
        return AskAsync(waitingOnly);
    }

    internal void SetFloating(bool value)
    {
        floating = quickHeader.IsVisible = value;
        nav.IsVisible = actions.IsVisible = list.IsVisible = summary.IsVisible = !value;
        if (value && page != Page.Ask) Select(Page.Ask);
        SyncQuickView();
    }

    private void SyncQuickView()
    {
        if (lastInputTarget != InputTarget)
        {
            lastInputTarget = InputTarget;
            if (connected) owner.UpdateAskInputTarget();
        }
        quickPrompts.IsVisible = floating && (!showingAnswer || displayed.Count == 0) && request is null && recording is null &&
            service.Options.Projects.Length > 0 && string.IsNullOrWhiteSpace(question.Text);
        voiceStrip.IsVisible = recording is not null;
        refresh.IsEnabled = !refreshing && recording is null && request is null;
        answerScroll.IsVisible = showingAnswer && recording is null && !string.IsNullOrEmpty(response.Text);
        lastPrompt.Text = previousQuestion;
        lastPrompt.IsVisible = floating && showingAnswer && previousQuestion is not null && recording is null;
        quickSources.IsVisible = floating && showingAnswer && displayed.Count > 0 && request is null && recording is null;
        if (quickSources.IsVisible)
        {
            startOver.IsEnabled = recording is null;
            sources.Content = $"Sources ({displayed.Count})";
            ToolTip.SetTip(firstSource, displayed[0].Title);
        }
    }
}
