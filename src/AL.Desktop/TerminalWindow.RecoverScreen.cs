using AL.Workspaces;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private const string RecoverScreenCommand = "Start saved profiles on this screen…";
    private const string RecoverScreenDialogTitle = "Start saved profiles?";
    private const string ConfirmRecoverScreen = "Start profiles";
    private readonly HashSet<(Guid Destination, WorkspaceSessionLink Source)> attemptedSavedProfileLinks = [];
    private bool recoveringScreen;

    private bool CanRecoverScreen(Guid screen) => !closing && !recoveringScreen && !splitting &&
        !restoringMainSnapshot && !importingScreen && controller.Connected &&
        displayedTab == screen && tabs.FindView(screen)?.IsRestored == true &&
        layouts.TryGetValue(screen, out var layout) && PlanScreenProfileStarts(layout, controller.Generation).Panes.Count > 0;

    private (List<WorkspacePaneSnapshot> Panes, int Duplicates, int Unavailable) PlanScreenProfileStarts(
        WorkspaceLayout layout, Guid generation)
    {
        var panesToStart = new List<WorkspacePaneSnapshot>();
        var seen = new HashSet<WorkspaceSessionLink>();
        var duplicates = 0;
        var unavailable = 0;
        foreach (var pane in layout.Panes)
        {
            if (pane.SessionId is not null || panes.GetValueOrDefault(pane.PaneId)?.Controller.Current is not null ||
                restoredPaneBindings.GetValueOrDefault(pane.PaneId) is not { Session: { } link } saved ||
                generation == Guid.Empty || link.OwnerGeneration == generation) continue;

            if (saved.ProfileId == "generic" || !controller.Shells.Contains(saved.ProfileId)) unavailable++;
            else if (attemptedSavedProfileLinks.Contains((generation, link)) || !seen.Add(link)) duplicates++;
            else panesToStart.Add(saved);
        }
        return (panesToStart, duplicates, unavailable);
    }

    private async Task RecoverScreenAsync(Guid screen)
    {
        if (!CanRecoverScreen(screen)) return;
        var generation = controller.Generation;
        var revision = activeViewRevision;
        var layout = layouts[screen];
        var (panesToStart, duplicates, unavailable) = PlanScreenProfileStarts(layout, generation);
        var count = panesToStart.Count;
        var terminals = count == 1 ? "1 new terminal" : $"{count} new terminals";
        bool IsCurrent() => !closing && !restoringMainSnapshot && !importingScreen && controller.Connected &&
            displayedTab == screen && activeViewRevision == revision && controller.Generation == generation &&
            ReferenceEquals(layouts.GetValueOrDefault(screen), layout);

        string SkippedPanes(string action)
        {
            var message = "";
            if (duplicates > 0) message += $" {action} {duplicates} duplicate or previously attempted {(duplicates == 1 ? "pane" : "panes")}.";
            if (unavailable > 0) message += $" {action} {unavailable} {(unavailable == 1 ? "pane" : "panes")} with unavailable profiles.";
            return message;
        }

        recoveringScreen = true;
        try
        {
            if (await ReadRecoveryProfileAsync() is not { } settings || !IsCurrent()) return;
            var folders = new Dictionary<Guid, string>();
            foreach (var pane in panesToStart)
                folders[pane.Id] = await TerminalFolders.ResolveAsync(pane.Session, settings.Folder);
            if (!IsCurrent()) return;
            var location = settings.Folder.Length > 0 ? $"Start in {settings.Folder}." :
                folders.Values.All(string.IsNullOrEmpty) ? "Each shell uses its default working directory." :
                "Check these folders suggested by terminal output.\n" + string.Join("\n", panesToStart.Select((pane, i) =>
                    $"{i + 1}. {ShellName(pane.ProfileId)} · {(folders[pane.Id].Length == 0 ? "Default" : folders[pane.Id])}")) + "\n";
            if (!await ConfirmAsync(RecoverScreenDialogTitle,
                $"Start {terminals} on this screen using the saved profiles? The previous terminals may still be running. " +
                $"{location} Saved commands are never replayed.{SkippedPanes("This will skip")}",
                ConfirmRecoverScreen)) return;

            if (await ReadRecoveryProfileAsync() != settings || !IsCurrent())
            {
                controller.SetMessage("Recovery settings or screen changed. Review again.");
                return;
            }
            var started = 0;
            var failed = 0;
            foreach (var saved in panesToStart)
            {
                bool CanStartSaved() => IsCurrent() && saved.Session is { } link && link.OwnerGeneration != controller.Generation &&
                    !attemptedSavedProfileLinks.Contains((generation, link)) && restoredPaneBindings.GetValueOrDefault(saved.Id) == saved &&
                    panes.GetValueOrDefault(saved.Id)?.Controller.Current is null;

                if (!CanStartSaved()) break;
                if (await StartRestoredMainProfileAsync(screen, saved.Id, CanStartSaved, folders[saved.Id]) is { } next)
                {
                    layout = next;
                    started++;
                }
                else failed++;
            }
            if (closing) return;
            var remaining = count - started - failed;
            var result = $"Started {started} of {count} planned terminals on this screen.";
            if (failed > 0) result += $" {failed} could not be connected; check Overview for any newly started terminal.";
            if (remaining > 0) result += " The screen or host changed during recovery.";
            ActiveController.SetMessage(result + SkippedPanes("Skipped"));
        }
        finally { recoveringScreen = false; }
    }
}
