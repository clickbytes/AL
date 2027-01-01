namespace AL.Desktop;

internal sealed record FolderSplit(WorkspaceLayout Layout, Func<string, string, Action<string>, Task> Open);

/// <summary>Starting two shells is conditional on the first new screen still being the destination.</summary>
internal sealed class FolderTerminals(IActivePane active, IScreenOpener opener, INotices notices, IActivity activity,
    Func<string, string, string, Task<bool>> confirm, Func<bool> pageOpen, Func<string?> defaultShell,
    Func<FolderSplit?> captureSplit, string noRoom)
{
    internal async Task OpenShellHereAsync(string folder)
    {
        if (opener.Blocker is { } reason) { notices.Post(reason, NoticeSeverity.Warning); return; }
        var current = active.Capture();
        if (!await confirm("New terminal", $"Start the default shell in {folder}?", "Start")) return;
        if (!current()) { notices.Refuse(CommandAvailability.Outdated); return; }
        LocalFiles.CheckFolder(folder);
        await opener.OpenShellAsync(null, folder);
    }

    internal async Task OpenFolderSplitAsync(string right, string? left = null)
    {
        var shell = defaultShell();
        if (shell is null || opener.Blocker is not null) { notices.Refuse("Choose an available shell first."); return; }
        var target = captureSplit();
        var current = active.Capture();
        var message = left is not null ? $"Open a new screen with two terminals?\n\nLeft    {left}\nRight  {right}"
            : $"Start a terminal to the right of the active pane in {right}?";
        if (!await confirm("Split terminals", message, "Open")) return;
        if (!current()) { notices.Refuse(CommandAvailability.Outdated); return; }
        LocalFiles.CheckFolder(right);
        if (left is not null)
        {
            LocalFiles.CheckFolder(left);
            using var opening = activity.Begin("Opening left folder · 1 of 2…");
            var first = await opener.OpenShellAsync(shell, left);
            if (first is null) return;
            // Never install the second shell beside a different screen, even during a slow launch.
            target = captureSplit();
            if (target is null || active.Controller.Current?.Id != first.Id ||
                target.Layout.Panes.Count != 1 || target.Layout.Panes.Single().SessionId != first.Id || pageOpen())
            {
                notices.Refuse("The first terminal opened, but its screen changed. The second terminal was not started.");
                return;
            }
        }
        if (target is null) { notices.Refuse(noRoom); return; }
        await target.Open(shell, right,
            reason => notices.Refuse(left is null ? reason : $"Left terminal opened. Right terminal failed. {reason}"));
    }
}
