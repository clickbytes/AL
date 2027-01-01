using Avalonia.Controls;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    internal Func<IVoiceSource> CreateVoiceSource
    {
        get => field ??= () => new VoiceProcess(Services.Voice.Runtime);
        init;
    }

    private VoiceTranscription Speech => field ??= new(Seen, Seen, Seen, Notices, new VoiceDialogHost(this, Dialogs),
        Seen, new(() => BlocksTerminalInput, CaptureSpeechPane, () => ActivePane ?? emptySurface,
            () => VoiceProcess.Installed ? bindings[WorkspaceActionIds.SpeechToText] : null));

    private Func<bool> CaptureSpeechPane()
    {
        var target = CaptureCommandTarget(ActiveViewId);
        return () => CommandBlocker(target) is null;
    }

    private Button BuildVoiceButton()
    {
        var button = ChromeButton(WorkspaceIcon.Microphone, "VoicePrompt", VoiceButton.Hint);
        HintShortcut(button, VoiceButton.Hint, WorkspaceActionIds.SpeechToText);
        return VoiceButton.Configure(button, brushes, () => TranscribeAsync(startImmediately: true));
    }

    // Indirect commands open the editor. Only the button and direct shortcut request capture.
    private Task OpenVoiceAsync() => TranscribeAsync(startImmediately: false);
    internal Task TranscribeAsync(bool startImmediately, bool fromShortcut = false) =>
        Speech.RunAsync(startImmediately, fromShortcut);
}
