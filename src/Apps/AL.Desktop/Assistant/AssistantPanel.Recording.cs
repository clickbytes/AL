using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;

namespace AL.Desktop;

internal sealed partial class AssistantPanel
{
    private CancellationTokenSource? recording;
    private TaskCompletionSource? stop;
    private bool submitFinal, decoding;
    private readonly TextBlock recordingState = new() { Name = "AskVoiceState" };
    private readonly WrapPanel voiceStrip = new() { IsVisible = false };
    private readonly Grid editor = new();
    private VoiceRecordingBorder? outline;
    private BusyIndicator.Operation? voiceProgress;
    private int displayedSecond;
    private readonly Stopwatch duration = new();
    private readonly DispatcherTimer elapsed = new();
    private readonly TextBlock clock = new() { Name = "AskVoiceTime", IsVisible = false };
    internal Action<AssistantCue, int> PlayCue { get; set; } = AssistantVoiceCues.Play;

    private void Cue(AssistantCue cue)
    {
        if (connected && service.Voice is { Sounds: true, Volume: > 0 } options)
            PlayCue(cue, options.Volume);
    }

    private void Listening(bool handsFree, string backend)
    {
        voiceProgress?.Dispose();
        voiceProgress = null;
        level.Reset();
        level.IsVisible = !owner.ReducedVoiceEffects;
        voiceButton.Listening(owner.ReducedVoiceEffects);
        displayedSecond = 0;
        clock.Text = "00:00 / 30";
        clock.IsVisible = true;
        duration.Restart();
        elapsed.Interval = TimeSpan.FromMilliseconds(owner.ReducedVoiceEffects ? 250 : 50);
        elapsed.Start();
        outline = owner.AssistantRecordingBorder();
        outline.Begin();
        outline.IsVisible = true;
        editor.Children.Add(outline);
        owner.SetAskRecording(outline);
        recordingState.Foreground = alert;
        recordingState.Text = $"● REC · {backend} · {(handsFree ? "Hands-free" : "Hold to talk")}";
        status.Text = handsFree ? "Enter to ask · Stop for draft · Esc to cancel" : "Release for draft · Esc to cancel";
        Cue(AssistantCue.Listening);
    }

    private void TickRecording()
    {
        var seconds = duration.Elapsed.TotalSeconds;
        var current = Math.Min(30, (int)seconds);
        if (displayedSecond != current)
        {
            displayedSecond = current;
            clock.Text = $"00:{current:00} / 30";
        }
        if (IsEffectivelyVisible && owner.IsActive) voiceButton.Tick(seconds);
    }

    private void ClearMeter()
    {
        elapsed.Stop();
        duration.Stop();
        voiceButton.EndCapture();
        recordingState.Foreground = muted;
        level.IsVisible = clock.IsVisible = false;
        if (outline is null) return;
        editor.Children.Remove(outline);
        owner.SetAskRecording(null);
        outline = null;
    }

    private void FinishVoice(bool send)
    {
        if (stop?.TrySetResult() != true)
        {
            if (decoding && !submitFinal) recordingState.Text = "Transcribing · draft";
            return;
        }
        if (outline is not null) AssistantVoiceCues.Play(AssistantCue.Captured, 0);
        submitFinal = send;
        mic.IsEnabled = false;
        recordingState.Text = outline is null ? "Cancelling…" : "● REC · Stopping…";
        status.Text = "Esc to cancel";
    }

    private void Captured()
    {
        // Also runs when the worker reached its sample cap without a Stop.
        stop?.TrySetResult();
        mic.IsEnabled = false;
        decoding = true;
        ClearMeter();
        voiceButton.Idle();
        recordingState.Text = submitFinal ? "Transcribing · then ask" : "Transcribing · draft";
        status.Text = "Microphone off · Esc to cancel";
        voiceProgress = thinking.Begin(status.Text);
    }

    private async Task RecordAsync(bool handsFree)
    {
        if (!VoiceProcess.Installed || !CanListen) return;
        var options = service.Voice;
        var original = question.Text ?? "";
        var prefix = original.Trim();
        var revision = service.Revision;
        var endpoint = handsFree && options.EndOnPause ? new AssistantEndpoint(options.PauseMs) : null;
        // Ignore the short ready cue and room echo for endpointing. Keep all microphone audio for STT.
        var ignore = options.Sounds && options.Volume > 0 ? 3 : 0;
        var heardPreview = false;
        var ready = false;
        var send = false;
        using var cancel = new CancellationTokenSource();
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        loading?.Cancel();
        thinking.Clear();
        focusCue.IsVisible = false;
        recording = cancel;
        activation.IsVisible = false;
        stop = finish;
        submitFinal = false;
        question.Focus();
        question.IsReadOnly = true;
        question.Foreground = muted;
        ask.IsEnabled = notes.IsEnabled = followUp.IsEnabled = false;
        voiceButton.Starting();
        recordingState.Text = "Starting STT…";
        status.Text = "Wait for the microphone · Esc to cancel";
        voiceProgress = thinking.Begin(status.Text);
        SyncQuickView();

        string Combine(string transcript) => string.Join(" ", new[] { prefix, transcript.Trim() }
            .Where(s => s.Length > 0));
        void Post(Action update, bool afterStop = false)
        {
            void Deliver()
            {
                if (connected && recording == cancel && (afterStop || !finish.Task.IsCompleted) && !cancel.IsCancellationRequested)
                    update();
            }
            if (Dispatcher.UIThread.CheckAccess()) Deliver();
            else Dispatcher.UIThread.Post(Deliver);
        }

        try
        {
            using var source = owner.CreateVoiceSource();
            var final = await source.RecordAsync(() => Post(() =>
            {
                if (ready) return;
                ready = true;
                Listening(handsFree, source.Backend);
            }), amplitude => Post(() =>
            {
                if (!ready) return;
                if (level.IsVisible) level.Push(amplitude);
                outline?.ShowLevel(amplitude);
                if (ignore > 0) { ignore--; return; }
                if (endpoint?.Push(amplitude) == true)
                    FinishVoice(options.AutoSubmit && immediateHoldAt is null && heardPreview && prefix.Length == 0 && question.IsFocused);
            }), preview => Post(() =>
            {
                if (!ready || string.IsNullOrWhiteSpace(preview.Text)) return;
                heardPreview = true;
                endpoint?.ObserveTranscript();
                question.Text = Combine(preview.Text);
                question.CaretIndex = question.Text.Length;
            }), () => Post(Captured, afterStop: true), finish.Task, cancel.Token);
            cancel.Token.ThrowIfCancellationRequested();
            if (!connected || revision != service.Revision) return;
            if (!ready || string.IsNullOrWhiteSpace(final))
            {
                question.Text = original;
                status.Text = ready ? "No speech recognized. Try again." : "STT stopped before recording.";
                if (ready) Cue(AssistantCue.Error);
                return;
            }
            var line = Combine(final);
            question.Text = line[..Math.Min(question.MaxLength, line.Length)];
            question.CaretIndex = question.Text.Length;
            send = submitFinal && owner.IsActive && question.IsFocused && IsEffectivelyVisible && !AlDialogHost.For(owner).IsOpen &&
                line.Length <= question.MaxLength;
            status.Text = line.Length > question.MaxLength ? "Question shortened. Review before sending." : "Draft ready · Enter to ask";
            if (owner.IsActive && IsEffectivelyVisible) Cue(AssistantCue.Captured);
        }
        catch (OperationCanceledException)
        {
            if (outline is not null) AssistantVoiceCues.Play(AssistantCue.Captured, 0);
            if (revision == service.Revision) question.Text = original;
            status.Text = "Recording cancelled.";
        }
        catch (Exception e) when (AssistantOptions.Expected(e))
        {
            if (revision == service.Revision) question.Text = original;
            status.Text = e is IOException && options.Device == VoiceDevice.GPU && !options.Fallback
                ? "Check CUDA and microphone access, or enable CPU fallback in Settings."
                : "STT unavailable. Check your microphone or type instead.";
            if (!cancel.IsCancellationRequested) Cue(AssistantCue.Error);
        }
        finally
        {
            voiceProgress?.Dispose();
            voiceProgress = null;
            ClearMeter();
            recording = null;
            decoding = false;
            immediateHoldAt = null;
            shortcutRecording = false;
            stop = null;
            question.IsReadOnly = false;
            question.ClearValue(TextBox.ForegroundProperty);
            ask.IsEnabled = mic.IsEnabled = notes.IsEnabled = followUp.IsEnabled = true;
            voiceButton.Idle();
            SyncQuickView();
        }
        if (send && connected) await AskAsync();
    }
}
