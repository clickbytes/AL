using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;

namespace AL.Desktop;

/// <summary>A recording as the panel shows it: state, level, time, the microphone button and the hold progress.
/// </summary>
internal sealed class AskVoiceStrip : IVoiceEditor, IVoiceGestureView
{
    /// <summary>What the strip asks of the panel.</summary>
    internal sealed record Host(Func<bool> Connected, Func<bool> Visible, Func<bool> CanListen,
        Func<bool> ShowingAnswer, Func<bool, Task> RecordAsync, Func<Task> Toggle, Action Sync);

    private readonly AssistantLook look;
    private readonly AskPrompt prompt;
    private readonly BusyIndicator thinking;
    private readonly TextBlock status;
    private readonly IAskVoiceHost owner;
    private readonly Host host;
    private readonly TextBlock recordingState = new() { Name = "AskVoiceState" };
    private readonly TextBlock clock = new() { Name = "AskVoiceTime", IsVisible = false };
    private readonly Stopwatch duration = new();
    private readonly DispatcherTimer elapsed = new();
    private readonly ProgressBar activation = new()
    {
        Name = "AskVoiceActivation", Height = 3, Minimum = 0, Maximum = 1,
        VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false, IsVisible = false
    };
    private readonly VoiceMeter level;
    private VoiceRecordingBorder? outline;
    private BusyIndicator.Operation? progress;
    private int displayedSecond;

    internal bool DecodingFinal { get; private set; }
    internal WrapPanel Row { get; } = new() { Name = "AskRecording", IsVisible = false };
    internal TextBlock Guidance { get; }
    internal Button Microphone { get; }
    internal AskVoiceButton MicrophoneFrame { get; }

    internal AskVoiceStrip(AssistantLook look, AskPrompt prompt, BusyIndicator thinking, TextBlock status,
        IAskVoiceHost owner, Host host)
    {
        (this.look, this.prompt, this.thinking, this.status) = (look, prompt, thinking, status);
        (this.owner, this.host) = (owner, host);
        AutomationProperties.SetLiveSetting(recordingState, AutomationLiveSetting.Polite);
        Guidance = AssistantLook.Label("", look.Muted);
        Guidance.Name = "AskRecordingHelp";
        Guidance.Margin = new Thickness(10, 0, 0, 2);
        Guidance.VerticalAlignment = VerticalAlignment.Center;
        var title = AssistantLook.Label("Ask AL", look.Accent);
        title.Margin = new Thickness(0, 0, 12, 0);
        title.FontWeight = Avalonia.Media.FontWeight.SemiBold;
        level = new VoiceMeter(look.Alert)
        {
            Name = "QuickAskMeter", IsVisible = false, Margin = new Thickness(0, 0, 6, 0)
        };
        Microphone = look.Button("STT", host.Toggle, "AssistantVoice");
        activation.Foreground = look.Accent;
        MicrophoneFrame = new AskVoiceButton(Microphone, activation, look.Text, look.Alert);
        recordingState.Foreground = look.Muted;
        recordingState.Margin = new Thickness(0, 0, 8, 0);
        clock.Foreground = look.Muted;
        elapsed.Tick += (_, _) => Tick();
        Row.Children.AddRange([title, recordingState, level, clock]);
    }

    public bool Connected => host.Connected();
    public string Draft => prompt.Question.Text ?? "";
    public string DraftHint => prompt.DraftHint;
    public int MaxLength => prompt.Question.MaxLength;
    public bool Focused => prompt.Question.IsFocused;
    public bool Attended => owner.IsActive && host.Visible();
    public bool CanSend => !prompt.LocalOnly && Attended && Focused && !owner.DialogOpen;
    public bool Installed => VoiceProcess.Installed;
    public bool CanListen => host.CanListen();
    public bool ShowingAnswer => host.ShowingAnswer();
    public bool ButtonHeld => Microphone.IsEffectivelyVisible && Microphone.IsPressed;

    public void Warm()
    {
        owner.PrepareVoice();
    }

    public void Holding(double? held)
    {
        activation.IsVisible = held is not null;
        if (held is { } value) activation.Value = owner.ReducedVoiceEffects ? 1 : value;
    }

    public Task RecordAsync(bool handsFree) => host.RecordAsync(handsFree);

    public void Starting()
    {
        prompt.Lock(recording: true);
        MicrophoneFrame.Starting();
        recordingState.Text = "Starting STT…";
        status.Text = "Wait for the microphone · Esc to cancel";
        Guidance.Text = status.Text;
        progress = thinking.Begin(status.Text);
        host.Sync();
    }

    public void Listening(bool handsFree, string backend)
    {
        progress?.Dispose();
        progress = null;
        level.Reset();
        level.IsVisible = !owner.ReducedVoiceEffects;
        MicrophoneFrame.Listening(owner.ReducedVoiceEffects);
        prompt.Ask.IsEnabled = handsFree;
        prompt.Question.Watermark = "Listening… Your words will appear here.";
        displayedSecond = 0;
        clock.Text = "00:00 / 30";
        clock.IsVisible = true;
        duration.Restart();
        elapsed.Interval = TimeSpan.FromMilliseconds(owner.ReducedVoiceEffects ? 250 : 50);
        elapsed.Start();
        outline = owner.AssistantRecordingBorder();
        outline.Begin();
        outline.IsVisible = true;
        prompt.Editor.Children.Add(outline);
        owner.SetAskRecording(outline);
        recordingState.Foreground = look.Alert;
        recordingState.Text = $"● REC · {backend} · {(handsFree ? "Hands-free" : "Hold to talk")}";
        status.Text = !handsFree ? "Release for draft · Esc to cancel"
            : prompt.LocalOnly ? "Enter or Stop for draft · Esc to cancel"
            : prompt.Global ? "Ask or Enter to review · Stop for draft · Esc to cancel"
            : "Ask or Enter to send · Stop for draft · Esc to cancel";
        Guidance.Text = status.Text;
    }

    public void Level(int amplitude)
    {
        if (level.IsVisible) level.Push(amplitude);
        outline?.ShowLevel(amplitude);
    }

    public void Type(string transcript)
    {
        prompt.Question.Text = transcript;
        prompt.Question.CaretIndex = prompt.Question.Text.Length;
    }

    public void Stopping(bool listening)
    {
        prompt.Ask.IsEnabled = false;
        Microphone.IsEnabled = false;
        recordingState.Text = listening ? "● REC · Stopping…" : "Cancelling…";
        status.Text = Guidance.Text = "Esc to cancel";
    }

    public void Decoding(bool send)
    {
        prompt.Ask.IsEnabled = false;
        Microphone.IsEnabled = false;
        ClearMeter();
        MicrophoneFrame.Idle();
        recordingState.Text = send && !prompt.LocalOnly ? "Transcribing · then ask" : "Transcribing · draft";
        DecodingFinal = true;
        prompt.Question.Watermark = "Finishing transcription…";
        status.Text = "Microphone off · Esc to cancel";
        progress = thinking.Begin(status.Text);
        host.Sync();
    }

    public void KeepingDraft() => recordingState.Text = "Transcribing · draft";
    public void Show(string message)
    {
        status.Text = "";
        prompt.ShowResult(message);
    }
    public void Restore(string draft) => prompt.Question.Text = draft;

    public void Ended()
    {
        progress?.Dispose();
        progress = null;
        ClearMeter();
        DecodingFinal = false;
        prompt.Lock(recording: false);
        Microphone.IsEnabled = true;
        MicrophoneFrame.Idle();
        host.Sync();
    }

    private void Tick()
    {
        var seconds = duration.Elapsed.TotalSeconds;
        var current = Math.Min(30, (int)seconds);
        if (displayedSecond != current)
        {
            displayedSecond = current;
            clock.Text = $"00:{current:00} / 30";
        }
        if (Attended) MicrophoneFrame.Tick(seconds);
    }

    private void ClearMeter()
    {
        elapsed.Stop();
        duration.Stop();
        MicrophoneFrame.EndCapture();
        recordingState.Foreground = look.Muted;
        level.IsVisible = clock.IsVisible = false;
        if (outline is null) return;
        prompt.Editor.Children.Remove(outline);
        owner.SetAskRecording(null);
        outline = null;
    }
}
