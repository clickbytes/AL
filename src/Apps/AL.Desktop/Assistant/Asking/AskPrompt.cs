using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace AL.Desktop;

/// <summary>The question editor with its button and options.</summary>
internal sealed class AskPrompt
{
    private readonly IBrush muted;
    private readonly Border focusCue = new()
    {
        Name = "AskInputFocus", BorderThickness = new Thickness(2), IsHitTestVisible = false, IsVisible = false
    };
    private int focusRevision;

    internal TextBox Question { get; } = new()
    {
        Name = "AssistantQuestion", Watermark = "Ask AL…", MaxLength = SharingPolicy.MaximumQuestion,
        TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, MinHeight = 38, MaxHeight = 94
    };
    internal Grid Editor { get; } = new();
    internal Button Ask { get; }
    internal CheckBox Notes { get; } = new() { Content = "Include saved decisions" };
    internal CheckBox FollowUp { get; } = new()
    {
        Name = "AssistantFollowUp", Content = "Follow up", IsVisible = false, Margin = new Thickness(8, 0, 0, 0)
    };
    internal bool FollowsUp => FollowUp is { IsVisible: true, IsChecked: true };

    /// <param name="quiet">No focus cue now: a recording runs or effects are reduced.</param>
    internal AskPrompt(AssistantLook look, Func<bool> quiet, Func<Task> ask)
    {
        muted = look.Muted;
        Ask = look.Button("Ask", ask, "AssistantSubmit");
        Ask.Foreground = look.Accent;
        focusCue.BorderBrush = look.Accent;
        Editor.Children.Add(Question);
        Editor.Children.Add(focusCue);
        Question.GotFocus += (_, _) => Highlight(quiet);
        ToolTip.SetTip(FollowUp, "Include your preceding question with the next request.");
        FollowUp.IsCheckedChanged += (_, _) =>
            Question.Watermark = FollowUp.IsChecked == true ? "Ask a follow-up…" : "Ask AL…";
        AutomationProperties.SetName(Question, "Ask AL");
    }

    internal void HideFocusCue() => focusCue.IsVisible = false;

    internal void OfferFollowUp(bool offer)
    {
        FollowUp.IsVisible = offer;
        FollowUp.IsChecked = offer;
    }

    /// <summary>While a question is on its way the button cancels it.</summary>
    internal void Asking(bool asking)
    {
        Ask.Content = asking ? "Cancel" : "Ask";
        Notes.IsEnabled = !asking;
    }

    /// <summary>While a recording runs the editor shows the transcript and takes no input.</summary>
    internal void Lock(bool recording)
    {
        if (recording) Question.Focus();
        Question.IsReadOnly = recording;
        if (recording) Question.Foreground = muted;
        else Question.ClearValue(TextBox.ForegroundProperty);
        Ask.IsEnabled = Notes.IsEnabled = FollowUp.IsEnabled = !recording;
    }

    /// <summary>Empties the draft. With <paramref name="sent"/> only while it still holds that question.</summary>
    internal void Clear(string? sent = null)
    {
        if (sent is null || Question.Text?.Trim() == sent) Question.Text = "";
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
