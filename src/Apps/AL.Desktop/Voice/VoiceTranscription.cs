using Avalonia.Controls;

namespace AL.Desktop;

/// <summary>Bind the entire draft, including a delayed final result, to the original terminal writer.</summary>
internal sealed class VoiceTranscription(IActivePane active, ICommandRunner commands, IWindowLife life,
    INotices notices, IVoiceDialogHost host, IAskVoiceHost voice, VoiceDestination destination)
{
    private VoiceDialog? currentDialog;

    internal void Disable() => currentDialog?.Disable();

    internal async Task RunAsync(bool startImmediately, bool fromShortcut)
    {
        var view = active.Terminal;
        var owner = active.Controller;
        if (!commands.Available || destination.Blocked() || owner.ActiveWriter is not { } target ||
            owner.Current is not { Exited: false } session || !view.CanWrite || view.Pasting)
        {
            notices.Refuse("Select a writable terminal to use STT.");
            return;
        }

        var currentPane = destination.Capture();
        bool SameTarget() => active.Terminal == view && active.Controller == owner &&
            currentPane() && target == owner.ActiveWriter && view.CanWrite && !view.Pasting;
        bool Current() => host.IsActive && !destination.Blocked() && SameTarget();

        if (!startImmediately) voice.PrepareVoice();
        using var source = voice.CreateVoiceSource();
        var label = $"{WorkspaceStyle.ProfileLabel(session.Shell)} · PID {session.ProcessId}";
        var receiver = new VoiceTarget(view, destination.Outline(), label, SameTarget, voice.ReducedVoiceEffects);
        var dialog = new VoiceDialog(host, receiver, source, destination.Shortcut());
        currentDialog = dialog;
        string? draft;
        try { draft = await dialog.RunAsync(startImmediately, fromShortcut); }
        finally { if (currentDialog == dialog) currentDialog = null; }
        if (!Current())
        {
            if (!life.Ending && draft is not null) notices.Refuse(CommandAvailability.Outdated);
            return;
        }
        view.Focus();
        if (string.IsNullOrWhiteSpace(draft)) return;
        var text = new Handoff(draft).Inline();
        await TerminalPaste.RunAsync(view, owner, target, Current, () => Task.FromResult<string?>(text),
            message => notices.Post(message, NoticeSeverity.Failure));
    }
}

internal sealed record VoiceDestination(Func<bool> Blocked, Func<Func<bool>> Capture, Func<Border> Outline,
    Func<KeyChord?> Shortcut);
