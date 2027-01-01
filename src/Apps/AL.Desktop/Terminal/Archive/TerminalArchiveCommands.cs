namespace AL.Desktop;

internal sealed class TerminalArchiveCommands(CommandScope scope, IActivePane active, WorkspaceContext workspace,
    IDialogs dialogs, IActivity activity, INotices notices, Action<ArchivedTerminal> show)
{
    private readonly TerminalArchiveCoordinator archives = new(() => WorkspaceStorage.Archives());

    internal async Task ArchiveTerminalAsync()
    {
        var owner = active.Controller;
        var id = workspace.Id;
        if (scope.Closing || owner.ActiveWriter is not { } target ||
            owner.Current is not { } session || active.Terminal.SearchFrame is not { Alternate: false } frame) return;
        var selection = scope.Capture(scope.View);
        try
        {
            if (!await dialogs.ConfirmAsync("Keep the terminal text?",
                $"Save up to 500 rows (64 KiB) from {session.Shell} · {session.ProcessId}? Output may contain secrets. " +
                "This replaces the kept text of this session. Protected for this Windows user, expires after 24 hours. " +
                "Only the latest 32 sessions keep their text.", "Keep text", ConfirmationKind.Neutral)) return;
            using var keeping = activity.Begin("Keeping terminal text…");
            var saved = await archives.SaveAsync(id, owner, target, frame,
                () => workspace.Id == id && scope.Blocker(selection) is null);
            if (!scope.Closing) notices.Post(saved ? "Terminal text kept for 24 hours." :
                "Terminal or its control changed. Nothing was kept.", saved ? NoticeSeverity.Success : NoticeSeverity.Warning);
        }
        catch (Exception e) when (TerminalArchiveMaintenance.Expected(e))
        {
            notices.Post("Could not keep the terminal text. Check the terminal and local storage.", NoticeSeverity.Failure);
        }
    }

    internal async Task ViewArchiveAsync()
    {
        var id = workspace.Id;
        try
        {
            using var reading = activity.Begin("Reading kept text…");
            var archive = await archives.ReadAsync(id);
            if (scope.Closing || workspace.Id != id) return;
            if (archive is null)
            {
                notices.Post("No kept text for this session.", NoticeSeverity.Information);
                return;
            }
            show(archive);
        }
        catch (Exception e) when (TerminalArchiveMaintenance.Expected(e))
        {
            notices.Post("Could not read the kept text for this Windows user.", NoticeSeverity.Failure);
        }
    }

    internal async Task DeleteArchiveAsync()
    {
        var id = workspace.Id;
        if (!await dialogs.ConfirmAsync("Delete the kept text?", "Remove the kept text of this session? Running terminals are unaffected.", "Delete kept text", ConfirmationKind.Destructive, WorkspaceIcon.Trash)
            || scope.Closing || workspace.Id != id) return;
        try
        {
            using var removing = activity.Begin("Deleting kept text…");
            await archives.DeleteAsync(id);
            notices.Post("Kept text removed.", NoticeSeverity.Success);
        }
        catch (Exception e) when (TerminalArchiveMaintenance.Expected(e))
        {
            notices.Post("Could not remove the kept text.", NoticeSeverity.Failure);
        }
    }
}
