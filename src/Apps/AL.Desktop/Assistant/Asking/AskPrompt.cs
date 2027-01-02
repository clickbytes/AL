using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Threading;

namespace AL.Desktop;

/// <summary>The question editor with its button and options.</summary>
internal sealed class AskPrompt
{
    private const string SendTip = "Send · Ctrl+Enter. New project sources and decisions require approval.";
    private readonly IBrush muted;
    private readonly Border focusCue = new()
    {
        Name = "AskInputFocus", BorderThickness = new Thickness(2), IsHitTestVisible = false, IsVisible = false
    };
    private int focusRevision;
    private string? resultDraft;
    private (bool Floating, bool Compact)? layout;

    internal TextBox Question { get; } = new()
    {
        Name = "AssistantQuestion", Watermark = "Ask AL…", MaxLength = SharingPolicy.MaximumQuestion,
        TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, MinHeight = 38, MaxHeight = 94
    };
    internal Grid Editor { get; } = new();
    internal TextBlock Hint { get; }
    internal Button Ask { get; }
    internal CheckBox Notes { get; } = new() { Content = "Include saved decisions" };
    internal CheckBox FollowUp { get; } = new()
    {
        Name = "AssistantFollowUp", Content = "Follow up", IsVisible = false, Margin = new Thickness(8, 0, 0, 0)
    };
    internal bool Global { get; private set; }
    internal bool LocalOnly { get; private set; }
    internal string DraftHint => LocalOnly
        ? "Draft ready · Select an account in Settings for chat or use Set up projects… for local activity."
        : "Draft ready · Enter to review";
    internal bool FollowsUp => FollowUp is { IsVisible: true, IsChecked: true };

    /// <param name="quiet">No focus cue now: a recording runs or effects are reduced.</param>
    internal AskPrompt(AssistantLook look, Func<bool> quiet, Func<Task> ask)
    {
        muted = look.Muted;
        Hint = AssistantLook.Label("STT is not installed. Type a question and press Send.", muted);
        Hint.Name = "AskInputHint";
        Hint.IsVisible = !VoiceProcess.Installed;
        AutomationProperties.SetLiveSetting(Hint, AutomationLiveSetting.Polite);
        // TextChanged can be delivered after the final transcript and its message.
        Question.TextChanged += (_, _) =>
        {
            if (resultDraft is null || resultDraft != (Question.Text ?? "")) HideResult();
        };
        Ask = look.Button("Send", ask, "AssistantSubmit");
        Ask.Foreground = Ask.BorderBrush = look.Accent;
        Ask.FontWeight = FontWeight.SemiBold;
        Ask.MinWidth = 78;
        ToolTip.SetTip(Ask, SendTip);
        focusCue.BorderBrush = look.Accent;
        ScrollViewer.SetVerticalScrollBarVisibility(Question, ScrollBarVisibility.Auto);
        Editor.Children.Add(Question);
        Editor.Children.Add(focusCue);
        Question.GotFocus += (_, _) => Highlight(quiet);
        ToolTip.SetTip(FollowUp, "Include your preceding question with the next request.");
        FollowUp.IsCheckedChanged += (_, _) =>
            Question.Watermark = FollowUp.IsChecked == true ? "Ask a follow-up…" : "Ask AL…";
        AutomationProperties.SetName(Question, "Ask AL");
    }

    internal void SetLayout(bool floating, bool compact)
    {
        if (layout == (floating, compact)) return;
        layout = (floating, compact);
        Question.MinHeight = !floating ? 38 : compact ? 54 : 76;
        Question.MaxHeight = floating ? 136 : 94;
        if (floating) Question.FontSize = compact ? 18 : 16;
        else Question.ClearValue(TextBox.FontSizeProperty);
    }

    // Activity refreshes own the panel status. Keep the outcome with the text it describes.
    internal void ShowResult(string message)
    {
        resultDraft = Question.Text ?? "";
        Hint.Text = message;
        Hint.IsVisible = true;
    }

    private void HideResult()
    {
        resultDraft = null;
        Hint.IsVisible = false;
    }

    internal void HideFocusCue() => focusCue.IsVisible = false;

    private bool speechEnabled = true;

    internal void SetSpeech(bool enabled)
    {
        HideResult();
        speechEnabled = enabled;
        Hint.Text = EmptyHint();
        Hint.IsVisible = enabled && !VoiceProcess.Installed && string.IsNullOrEmpty(Question.Text);
    }

    private string EmptyHint() => !speechEnabled ? "Type a question and press Send." :
        VoiceProcess.Installed ? "Type a question or press STT to speak."
            : "STT is not installed. Type a question and press Send.";

    // A Global draft does not contain project context and can survive a settings change.
    internal void ResetScope(bool global, bool localOnly)
    {
        var keep = Global && !Question.IsReadOnly && !string.IsNullOrWhiteSpace(Question.Text);
        SetContext(global, localOnly);
        if (keep) ShowResult(DraftHint);
        else if (!string.IsNullOrEmpty(Question.Text)) Clear();
    }

    internal void SetContext(bool global, bool localOnly)
    {
        if (global != Global) HideResult();
        Global = global;
        LocalOnly = global && localOnly;
        Notes.IsVisible = !global;
        if (global) Notes.IsChecked = false;
    }

    internal void ExplainEmpty()
    {
        ShowResult(EmptyHint());
        Question.Focus();
    }

    internal void OfferFollowUp(bool offer)
    {
        FollowUp.IsVisible = offer;
        FollowUp.IsChecked = offer;
    }

    /// <summary>While a question is on its way the button cancels it.</summary>
    internal void Asking(bool asking)
    {
        if (asking) HideResult();
        Ask.Content = asking ? "Cancel" : "Send";
        ToolTip.SetTip(Ask, asking ? "Cancel request · Esc" : SendTip);
        Notes.IsEnabled = !asking;
    }

    /// <summary>While a recording runs the editor shows the transcript and takes no input.</summary>
    internal void Lock(bool recording)
    {
        if (recording)
        {
            Question.Focus();
            HideResult();
        }
        Question.Watermark = recording ? "Preparing the microphone…" : FollowsUp ? "Ask a follow-up…" : "Ask AL…";
        // A pointer press on Send must not leave the editor and disarm the final transcript.
        Ask.Focusable = !recording;
        Question.IsReadOnly = recording;
        if (recording) Question.Foreground = muted;
        else Question.ClearValue(TextBox.ForegroundProperty);
        Ask.IsEnabled = Notes.IsEnabled = FollowUp.IsEnabled = !recording;
    }

    /// <summary>Empties the draft. With <paramref name="sent"/> only while it still holds that question.</summary>
    internal void Clear(string? sent = null)
    {
        if (sent is null || Question.Text?.Trim() == sent)
        {
            HideResult();
            Question.Text = "";
        }
    }

    private void Highlight(Func<bool> quiet)
    {
        if (quiet()) return;
        var current = ++focusRevision;
        focusCue.IsVisible = true;
        DispatcherTimer.RunOnce(() =>
        {
            if (focusRevision == current) focusCue.IsVisible = false;
        }, TimeSpan.FromMilliseconds(180));
    }
}
