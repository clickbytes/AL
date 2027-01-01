using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Threading;

namespace AL.Desktop;

internal sealed partial class AssistantPanel
{
    private const int DoubleTapMs = 350;
    private long? lastTap;
    private long? immediateHoldAt;
    private readonly ProgressBar activation = new()
    {
        Name = "AskVoiceActivation", Height = 3, Minimum = 0, Maximum = 1,
        VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false, IsVisible = false
    };
    private int press;
    private bool holding, shortcutHeld, shortcutRecording;

    private bool CanListen => connected && owner.IsActive && IsEffectivelyVisible && page == Page.Ask &&
        !AlDialogHost.For(owner).IsOpen && recording is null && request is null;

    internal void ActivateVoice(bool shortcut, bool opening)
    {
        if (!VoiceProcess.Installed) return;
        if (shortcut && recording is not null) { FinishVoice(false); return; }
        if (!CanListen) return;

        var options = service.Voice;
        if (options.Warm && owner.WarmAssistantVoice) VoiceRuntime.Prepare();
        var doubleTap = shortcut && lastTap is long when && Environment.TickCount64 - when <= DoubleTapMs;
        lastTap = null;
        if (doubleTap || (opening && !showingAnswer && options.ListenOnOpen && string.IsNullOrWhiteSpace(question.Text)))
        {
            if (shortcut && !doubleTap) immediateHoldAt = Environment.TickCount64 + options.HoldMs;
            _ = UiCommand.RunAsync(() => RecordAsync(handsFree: true), "STT");
            return;
        }
        if (!shortcut) return;
        shortcutHeld = true;
        _ = HoldAsync(++press, shortcut: true);
    }

    private async Task HoldAsync(int current, bool shortcut)
    {
        var delay = service.Voice.HoldMs;
        var start = Environment.TickCount64;
        while (Environment.TickCount64 - start < delay)
        {
            // PointerPressed tunnels here before the button sets IsPressed.
            if (current != press || (shortcut && !shortcutHeld)) return;
            var elapsedMs = Environment.TickCount64 - start;
            if (elapsedMs >= 100 && CanListen)
            {
                activation.IsVisible = true;
                activation.Value = owner.ReducedVoiceEffects ? 1 : (double)elapsedMs / delay;
            }
            await Task.Delay((int)Math.Clamp(delay - elapsedMs, 1, 32));
        }
        if (current != press) return;
        activation.IsVisible = false;
        if (!CanListen) return;
        if (shortcut)
        {
            if (!shortcutHeld || !question.IsFocused) return;
            shortcutRecording = true;
        }
        else
        {
            if (!mic.IsEffectivelyVisible || !mic.IsPressed) return;
            holding = true;
        }
        await UiCommand.RunAsync(() => RecordAsync(handsFree: false), "STT");
    }

    internal void ReleaseShortcut()
    {
        if (immediateHoldAt is long threshold)
        {
            immediateHoldAt = null;
            if (Environment.TickCount64 >= threshold) FinishVoice(false);
            return;
        }
        if (!shortcutHeld) return;
        activation.IsVisible = false;
        shortcutHeld = false;
        if (shortcutRecording) FinishVoice(false);
        else if (CanListen) lastTap = Environment.TickCount64;
    }

    private void ConfigureVoiceButton()
    {
        activation.Foreground = accent;
        question.LostFocus += (_, _) =>
        {
            lastTap = null;
            if (recording is null) return;
            // A pending final transcript must not ask after the user has left the editor.
            submitFinal = false;
            FinishVoice(false);
        };
        mic.AddHandler(PointerPressedEvent, (_, e) =>
        {
            lastTap = null;
            if (CanListen && e.GetCurrentPoint(mic).Properties.IsLeftButtonPressed)
                _ = HoldAsync(++press, shortcut: false);
        }, RoutingStrategies.Tunnel);
        mic.AddHandler(PointerReleasedEvent, (_, _) => EndPointerHold(), RoutingStrategies.Tunnel, handledEventsToo: true);
        mic.PointerCaptureLost += (_, _) => EndPointerHold();
    }

    private void EndPointerHold()
    {
        activation.IsVisible = false;
        press++;
        if (!holding) return;
        FinishVoice(false);
        // The button may still raise Click during this same pointer release.
        Dispatcher.UIThread.Post(() => holding = false, DispatcherPriority.Send);
    }

    private Task ToggleMicrophoneAsync()
    {
        if (holding) return Task.CompletedTask;
        if (recording is null) return RecordAsync(handsFree: true);
        FinishVoice(false);
        return Task.CompletedTask;
    }

    private void SubmitKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && CancelPending()) { e.Handled = true; return; }
        if (e.Key != Key.Enter) return;
        if (recording is not null)
        {
            e.Handled = true;
            FinishVoice(e.KeyModifiers == KeyModifiers.None);
            return;
        }
        if (e.KeyModifiers != KeyModifiers.None) return;
        e.Handled = true;
        if (request is null) _ = UiCommand.RunAsync(AskAsync, "Ask AL");
    }

    private void ResetVoiceGestures()
    {
        press++;
        activation.IsVisible = false;
        immediateHoldAt = null;
        shortcutHeld = false;
        lastTap = null;
    }

    internal bool CancelPending(bool keepAnswer = false)
    {
        ResetVoiceGestures();
        if (recording is null && request is null) return false;
        submitFinal = false;
        recording?.Cancel();
        if (!keepAnswer) request?.Cancel();
        return true;
    }

    private void Deactivated(object? sender, EventArgs e)
    {
        ResetVoiceGestures();
        submitFinal = false;
        FinishVoice(false);
    }
}
