using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;

namespace AL.Desktop;

// Keep the anchor fixed as the label changes. The ring never competes for focus
// or hit-testing, and the static label remains legible between pulses.
internal sealed class AskVoiceButton : Grid
{
    private readonly Button action;
    private readonly IBrush normal, alert;
    private readonly Border ring;
    private readonly ScaleTransform scale = new();

    internal AskVoiceButton(Button action, ProgressBar hold, IBrush normal, IBrush alert)
    {
        this.action = action;
        this.normal = normal;
        this.alert = alert;
        IsVisible = VoiceProcess.Installed;
        action.MinWidth = 66;
        ring = new Border
        {
            Name = "AskVoicePulse", IsVisible = false, IsHitTestVisible = false,
            BorderThickness = new Thickness(1), BorderBrush = alert, Margin = action.Margin,
            RenderTransform = scale
        };
        Children.AddRange([action, ring, hold]);
        Idle();
    }

    private void Describe(string label, string description)
    {
        action.Content = label;
        AutomationProperties.SetName(action, description);
        ToolTip.SetTip(action, description);
    }

    internal void Idle()
    {
        EndCapture();
        Describe("STT", "Ask AL · Click or double-tap the shortcut for hands-free STT. Hold to leave a draft.");
    }

    internal void Starting() => Describe("Cancel", "Cancel STT startup · Esc");

    internal void Listening(bool reduced)
    {
        Describe("■ Stop", "Stop recording and keep a question draft · Shift+Enter");
        action.Foreground = alert;
        ring.IsVisible = !reduced;
        Tick(0);
    }

    internal void Tick(double seconds)
    {
        if (!ring.IsVisible) return;
        var phase = seconds / 1.45 % 1;
        scale.ScaleX = 1 + .13 * phase;
        scale.ScaleY = 1 + .35 * phase;
        ring.Opacity = (1 - phase) * (1 - phase);
    }

    internal void EndCapture()
    {
        ring.IsVisible = false;
        action.Foreground = normal;
    }
}
