using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    internal Func<IVoiceSource> CreateVoiceSource
    {
        get => field ??= () => new VoiceProcess(Services.Voice.Runtime);
        init;
    }

    private Button BuildVoiceButton()
    {
        const string hint = "Start STT (speech to text) · Tap the shortcut to toggle or hold to talk";
        var microphone = ChromeButton(WorkspaceIcon.Microphone, "VoicePrompt", hint);
        HintShortcut(microphone, hint, WorkspaceActionIds.SpeechToText);
        var label = Label("STT", WorkspaceStyle.FontSize, Accent);
        label.FontWeight = FontWeight.SemiBold;
        microphone.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 5,
            Children = { WorkspaceStyle.Icon(WorkspaceIcon.Microphone), label }
        };
        microphone.Foreground = Accent;
        microphone.Width = double.NaN;
        microphone.Height = 22;
        microphone.Padding = new Thickness(7, 0);
        microphone.Margin = new Thickness(3, 0);
        microphone.BorderThickness = new Thickness(1);
        microphone.BorderBrush = ThemeBorder;
        microphone.Click += (_, _) => _ = UiCommand.RunAsync(StartTranscriptionAsync, hint);
        return microphone;
    }

    // Only the dedicated button and a direct keyboard gesture start capture immediately.
    // Commands invoked indirectly must wait for an explicit Record action in the dialog.
    private Task StartTranscriptionAsync() => TranscribeAsync(startImmediately: true);
    private Task OpenVoiceAsync() => TranscribeAsync(startImmediately: false);

    internal async Task TranscribeAsync(bool startImmediately, bool fromShortcut = false)
    {
        var view = ActiveTerminal;
        var owner = ActiveController;
        if (!CommandsAvailable || BlocksTerminalInput || owner.ActiveWriter is not { } target ||
            owner.Current is not { Exited: false } session || !view.CanWrite || view.Pasting)
        {
            Refuse("Select a writable terminal to use STT.");
            return;
        }
        var capture = CaptureCommandTarget(ActiveViewId);
        bool SameTarget() => ActiveTerminal == view && ActiveController == owner &&
            CommandBlocker(capture) is null && target == owner.ActiveWriter && view.CanWrite && !view.Pasting;
        bool Current() => IsActive && !BlocksTerminalInput && SameTarget();
        if (!startImmediately && !isDiagnostic) Services.Voice.Runtime.Prepare();
        using var source = CreateVoiceSource();
        var destination = new VoiceTarget(view, ActivePane ?? emptySurface, $"{ShellName(session.Shell)} · PID {session.ProcessId}",
            SameTarget, currentAppearance?.ReducedEffects ?? false);
        var shortcut = VoiceProcess.Installed ? bindings[WorkspaceActionIds.SpeechToText] : null;
        var draft = await new VoiceDialog(new VoiceDialogHost(this, Dialogs), destination, source, shortcut)
            .RunAsync(startImmediately, fromShortcut);
        if (!Current())
        {
            if (!closing && draft is not null) Refuse(CommandAvailability.Outdated);
            return;
        }
        view.Focus();
        if (string.IsNullOrWhiteSpace(draft)) return;
        var text = new Handoff(draft).Inline();
        await TerminalPaste.RunAsync(view, owner, target, Current, () => Task.FromResult<string?>(text),
            message => Notify(message, NoticeSeverity.Failure));
    }
}
