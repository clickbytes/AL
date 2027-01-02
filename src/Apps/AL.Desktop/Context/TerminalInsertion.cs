using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>Wait for the first frame and recheck the writer before and after consent.</summary>
internal sealed class TerminalInsertion(IActivePane active, IWindowLife life, IDialogs dialogs,
    IActivity activity, INotices notices, InputScopes input, WorkspaceToolHost pages, Func<Func<bool>> capturePane)
{
    internal async Task ReviewAsync(SessionInfo expected, Handoff content)
    {
        var owner = active.Controller;
        var view = active.Terminal;
        var activation = owner.Activation;
        var generation = owner.Generation;
        using (activity.Begin($"Waiting for input · PID {expected.ProcessId}…"))
        for (var attempt = 0; attempt < 50 && owner.Frame is null; attempt++)
        {
            if (life.Ending || owner.Current?.Id != expected.Id || !owner.Connected) break;
            await Task.Delay(50);
            if (owner.Activation != activation || owner.Generation != generation || owner != active.Controller || view != active.Terminal)
            {
                notices.Refuse(CommandAvailability.Outdated);
                return;
            }
        }
        if (owner.Current is not { Exited: false } shown || shown.Id != expected.Id ||
            shown.StartedUtcTicks != expected.StartedUtcTicks || owner.ActiveWriter is not { } target ||
            !view.CanWrite || view.Pasting || pages.IsVisible)
        {
            notices.Refuse("The selected terminal is unavailable or read-only. Nothing was inserted.");
            return;
        }
        var capture = capturePane();
        bool Valid() => content.StillAllowed?.Invoke() != false && input.TerminalHasKeys && active.Terminal == view && active.Controller == owner &&
            capture() && target == owner.ActiveWriter;
        var text = content.Paths is null ? content.Inline() : content.Text;
        if (string.IsNullOrWhiteSpace(text)) return;
        var description = content.Paths is null ? "Line breaks and control keys become spaces." : "Use the shell's path quoting.";
        var preview = text.Length <= 600 ? text : text[..600] + $"\n… {text.Length:N0} characters total";
        var title = $"Insert into {WorkspaceStyle.ProfileLabel(shown.Shell)} · PID {shown.ProcessId}?";
        if (content.StillAllowed is not null && !Valid()) { notices.Refuse(CommandAvailability.Outdated); return; }
        if (content.StillAllowed is not null && content.Paths is null)
        {
            if (!await AssistantReview.ShowAsync(dialogs, title,
                $"{description} AL will not press Enter.\n\n{text}", "Insert")) return;
        }
        else if (!await dialogs.ConfirmAsync(title, $"{description} AL will not press Enter.\n\n{preview}",
            "Insert", ConfirmationKind.Neutral)) return;
        if (!Valid()) { notices.Refuse(CommandAvailability.Outdated); return; }
        if (content.Paths is { } paths) await view.InsertPathsAsync(paths);
        else await TerminalPaste.RunAsync(view, owner, target, Valid, () => Task.FromResult<string?>(text),
            message => notices.Post(message, NoticeSeverity.Failure));
    }
}
