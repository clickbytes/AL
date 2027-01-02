using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace AL.Desktop;

/// <summary>What a press of the shortcut or the microphone depends on, and how a hold shows.</summary>
internal interface IVoiceGestureView
{
    /// <summary>The local speech package is there.</summary>
    bool Installed { get; }
    bool CanListen { get; }
    bool ShowingAnswer { get; }
    bool Focused { get; }
    string Draft { get; }
    bool ButtonHeld { get; }
    /// <summary>Loads the model before the first recording.</summary>
    void Warm();
    /// <summary>How far a hold has come, or null to hide it.</summary>
    void Holding(double? progress);
    Task RecordAsync(bool handsFree);
}

/// <summary>How a press of the shortcut or of the microphone becomes a recording: hold to talk, double tap or
/// hands-free.</summary>
/// <param name="later">Runs an update on the UI thread after the event that is being handled.</param>
internal sealed class AskVoiceGestures(IVoiceGestureView view, AskVoice voice, IVoiceSettings settings,
    Action<Action> later)
{
    private const int DoubleTapMs = 350;
    private long? lastTap;
    private long? immediateHoldAt;
    private int press;
    private bool holding, shortcutHeld, shortcutRecording;

    /// <summary>The shortcut that opened hands-free recording is still down: a pause must not send.</summary>
    internal bool Held => immediateHoldAt is not null;

    internal void Attach(Button microphone)
    {
        microphone.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
            PointerDown(e.GetCurrentPoint(microphone).Properties.IsLeftButtonPressed), RoutingStrategies.Tunnel);
        microphone.AddHandler(InputElement.PointerReleasedEvent, (_, _) => PointerUp(), RoutingStrategies.Tunnel,
            handledEventsToo: true);
        microphone.PointerCaptureLost += (_, _) => PointerUp();
    }

    internal void Activate(bool shortcut, bool opening)
    {
        if (!view.Installed) return;
        if (shortcut && voice.Recording) { voice.Finish(false); return; }
        if (!view.CanListen) return;

        var options = settings.Voice;
        if (options.Warm) view.Warm();
        var doubleTap = shortcut && lastTap is long when && Environment.TickCount64 - when <= DoubleTapMs;
        lastTap = null;
        if (doubleTap || (opening && !view.ShowingAnswer && options.ListenOnOpen &&
            string.IsNullOrWhiteSpace(view.Draft)))
        {
            if (shortcut && !doubleTap) immediateHoldAt = Environment.TickCount64 + options.HoldMs;
            _ = UiCommand.RunAsync(() => view.RecordAsync(handsFree: true), "STT");
            return;
        }
        if (!shortcut) return;
        shortcutHeld = true;
        _ = HoldAsync(++press, shortcut: true);
    }

    /// <summary>The shortcut went up.</summary>
    internal void Release()
    {
        if (immediateHoldAt is long threshold)
        {
            immediateHoldAt = null;
            if (Environment.TickCount64 >= threshold) voice.Finish(false);
            return;
        }
        if (!shortcutHeld) return;
        view.Holding(null);
        shortcutHeld = false;
        if (shortcutRecording) voice.Finish(false);
        else if (view.CanListen) lastTap = Environment.TickCount64;
    }

    internal void PointerDown(bool primary)
    {
        lastTap = null;
        if (view.CanListen && primary) _ = HoldAsync(++press, shortcut: false);
    }

    internal void PointerUp()
    {
        view.Holding(null);
        press++;
        if (!holding) return;
        voice.Finish(false);
        // The button may still raise Click during this same pointer release.
        later(() => holding = false);
    }

    /// <summary>A click of the microphone starts hands-free recording or stops the running one.</summary>
    internal Task ToggleAsync()
    {
        if (holding || !voice.Recording && !view.CanListen) return Task.CompletedTask;
        if (!voice.Recording) return view.RecordAsync(handsFree: true);
        voice.Finish(false);
        return Task.CompletedTask;
    }

    internal void ForgetTap() => lastTap = null;

    internal void Reset()
    {
        press++;
        view.Holding(null);
        immediateHoldAt = null;
        shortcutHeld = shortcutRecording = holding = false;
        lastTap = null;
    }

    internal void RecordingEnded()
    {
        immediateHoldAt = null;
        shortcutRecording = false;
    }

    private async Task HoldAsync(int current, bool shortcut)
    {
        var delay = settings.Voice.HoldMs;
        var start = Environment.TickCount64;
        while (Environment.TickCount64 - start < delay)
        {
            // PointerPressed tunnels here before the button sets IsPressed.
            if (current != press || (shortcut && !shortcutHeld)) return;
            var elapsed = Environment.TickCount64 - start;
            if (elapsed >= 100 && view.CanListen) view.Holding((double)elapsed / delay);
            await Task.Delay((int)Math.Clamp(delay - elapsed, 1, 32));
        }
        if (current != press) return;
        view.Holding(null);
        if (!view.CanListen) return;
        if (shortcut)
        {
            if (!shortcutHeld || !view.Focused) return;
            shortcutRecording = true;
        }
        else
        {
            if (!view.ButtonHeld) return;
            holding = true;
        }
        await UiCommand.RunAsync(() => view.RecordAsync(handsFree: false), "STT");
    }
}
