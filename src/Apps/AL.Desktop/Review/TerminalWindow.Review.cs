namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private readonly Dictionary<Guid, ReviewTasks> reviews = [];

    private ReviewTasks TasksForReview()
    {
        if (!reviews.TryGetValue(Workspace.Id, out var board)) reviews[Workspace.Id] = board = new();
        return board;
    }

    private async Task ReviewTaskAsync(ReviewItem? addition = null)
    {
        var current = CaptureLocationTarget();
        var target = CaptureCommandTarget(ActiveViewId);
        // The review itself owns the modal input scope. Disallow other commands until it closes.
        bool SameSource() => !tools.IsVisible && CommandBlocker(target) is null;
        var board = TasksForReview();
        var page = addition is not null ? ReviewPage.Context :
            board.Current.Folder is null && board.Current.Items.Count > 0 ? ReviewPage.Context : ReviewPage.Changes;
        var hint = addition is not null ? board.Current.Add(addition) : "";
        while (current())
        {
            var dialog = new TaskReviewDialog(Dialogs, board, CollectProblemsAsync, SameSource);
            var next = await dialog.ShowAsync(page, hint);
            if (!current() || next is null) return;
            hint = "";
            page = dialog.Page;
            switch (next)
            {
                case ReviewRequest.NewTask:
                    if (await WorkspaceSnapshotDialog.NameAsync(Dialogs, "New task", "Task name", "Create") is { } name && current())
                    {
                        if (!board.Create(name)) hint = "Use a different task name, up to 100 characters.";
                        else page = ReviewPage.Changes;
                    }
                    break;
                case ReviewRequest.Folder:
                    var folder = await Dialogs.PickFolderAsync("Choose a folder in a trusted Git repository");
                    if (folder is null || !current() || !await Dialogs.ConfirmAsync("Read Git changes",
                        $"Run Git to read changes in the repository containing this folder?\n\n{folder}\n\nOnly choose a repository you trust.",
                        "Read changes", ConfirmationKind.Neutral) || !current()) break;
                    try
                    {
                        var status = await Task.Run(() => ReviewGit.ReadAsync(folder, CancellationToken.None));
                        if (!current()) return;
                        board.Current.Connect(status.Root);
                        page = ReviewPage.Changes;
                    }
                    catch (Exception ex) when (LocationFailure(ex)) { hint = ex.Message; }
                    break;
                case ReviewRequest.Send:
                    var draft = new Handoff(board.Current.Format());
                    await SendToAsync(draft);
                    return;
            }
        }
    }

    private async Task<ReviewItem[]> CollectProblemsAsync()
    {
        var views = new HashSet<TerminalView> { ActiveTerminal };
        if (ActiveLayout is { } layout)
            foreach (var leaf in layout.Panes)
            {
                if (leaf.PaneId == PrimaryViewId) views.Add(terminal);
                else if (panes.TryGetValue(leaf.PaneId, out var split)) views.Add(split.Terminal);
            }
        var snapshots = await Task.WhenAll(views.Select(view => view.ReadOutputDiagnosticsAsync()));
        return snapshots.SelectMany(rows => rows).Distinct()
            .Select(row => new ReviewItem(row.Location.Display, row.Message)).Take(200).ToArray();
    }
}
