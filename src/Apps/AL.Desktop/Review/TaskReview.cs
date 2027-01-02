namespace AL.Desktop;

internal sealed class TaskReview(WorkspaceContext workspace, IActivePane active, IPanes panes, IDialogs dialogs,
    WorkspaceToolHost pages, Func<Func<bool>> capturePane, HandoffPicker handoff, Func<Func<bool>> captureAccess)
{
    private readonly Dictionary<Guid, ReviewTasks> reviews = [];

    private ReviewTasks TasksForReview()
    {
        if (!reviews.TryGetValue(workspace.Id, out var board)) reviews[workspace.Id] = board = new();
        return board;
    }

    internal async Task ShowAsync(ReviewItem? addition = null)
    {
        var allowed = captureAccess();
        var owner = active.Capture();
        bool current() => allowed() && owner();
        if (!current()) return;
        var target = capturePane();
        // The review itself owns the modal input scope. Disallow other commands until it closes.
        bool SameSource() => allowed() && !pages.IsVisible && target();
        var board = TasksForReview();
        var page = addition is not null ? ReviewPage.Context :
            board.Current.Folder is null && board.Current.Items.Count > 0 ? ReviewPage.Context : ReviewPage.Changes;
        var hint = addition is not null ? board.Current.Add(addition) : "";
        while (current())
        {
            var dialog = new TaskReviewDialog(dialogs, board, CollectProblemsAsync, SameSource);
            var next = await dialog.ShowAsync(page, hint);
            if (!current() || next is null) return;
            hint = "";
            page = dialog.Page;
            switch (next)
            {
                case ReviewRequest.NewTask:
                    if (await WorkspaceSnapshotDialog.NameAsync(dialogs, "New task", "Task name", "Create") is { } name && current())
                    {
                        if (!board.Create(name)) hint = "Use a different task name, up to 100 characters.";
                        else page = ReviewPage.Changes;
                    }
                    break;
                case ReviewRequest.Folder:
                    var folder = await dialogs.PickFolderAsync("Choose a folder in a trusted Git repository");
                    if (folder is null || !current() || !await dialogs.ConfirmAsync("Read Git changes",
                        $"Run Git to read changes in the repository containing this folder?\n\n{folder}\n\nOnly choose a repository you trust.",
                        "Read changes", ConfirmationKind.Neutral) || !current()) break;
                    try
                    {
                        var status = await Task.Run(() => ReviewGit.ReadAsync(folder, CancellationToken.None));
                        if (!current()) return;
                        board.Current.Connect(status.Root);
                        page = ReviewPage.Changes;
                    }
                    catch (Exception ex) when (FileLocations.CanReport(ex)) { hint = ex.Message; }
                    break;
                case ReviewRequest.Send:
                    // Choosing another terminal deliberately changes the active pane. Only the
                    // feature and project must stay current through the final insertion.
                    var draft = new Handoff(board.Current.Format(), StillAllowed: allowed);
                    await handoff.SendToAsync(draft);
                    return;
            }
        }
    }

    private async Task<ReviewItem[]> CollectProblemsAsync()
    {
        var views = new HashSet<TerminalView> { active.Terminal };
        if (panes.ActiveLayout is { } layout)
            foreach (var leaf in layout.Panes)
                if (panes.Views.TryGetValue(leaf.PaneId, out var pane)) views.Add(pane.Latest());
        var snapshots = await Task.WhenAll(views.Select(view => view.ReadOutputDiagnosticsAsync()));
        return snapshots.SelectMany(rows => rows).Distinct()
            .Select(row => new ReviewItem(row.Location.Display, row.Message)).Take(200).ToArray();
    }
}
