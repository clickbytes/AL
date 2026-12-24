using AL.Workspaces;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private const string RecoverScreenCommand = "Start saved profiles on this screen…";
    private const string RecoverScreenDialogTitle = "Start saved profiles?";
    private const string ConfirmRecoverScreen = "Start profiles";
    private readonly ScreenProfileRecovery profileRecovery = new();
    private bool recoveringScreen;

    private bool CanRecoverScreen(Guid screen) => !closing && !recoveringScreen && !splitting &&
        !restoringMainSnapshot && !importingScreen && controller.Connected &&
        displayedTab == screen && tabs.FindView(screen)?.IsRestored == true &&
        layouts.TryGetValue(screen, out var layout) && PlanScreenProfileStarts(layout, controller.Generation).Panes.Count > 0;

    private ScreenRecoveryPlan PlanScreenProfileStarts(WorkspaceLayout layout, Guid generation) =>
        profileRecovery.Plan(layout, generation, OfferedShells, restoredPaneBindings,
            id => panes.GetValueOrDefault(id)?.Controller.Current is not null);

    private async Task RecoverScreenAsync(Guid screen)
    {
        if (!CanRecoverScreen(screen)) return;
        var generation = controller.Generation;
        var revision = navigation.Revision;
        var layout = layouts[screen];
        var plan = PlanScreenProfileStarts(layout, generation);
        var panesToStart = plan.Panes;
        var count = panesToStart.Count;
        var terminals = count == 1 ? "1 new terminal" : $"{count} new terminals";
        bool IsCurrent() => !closing && !restoringMainSnapshot && !importingScreen && controller.Connected &&
            displayedTab == screen && navigation.Revision == revision && controller.Generation == generation &&
            ReferenceEquals(layouts.GetValueOrDefault(screen), layout);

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
                $"Start {terminals} on this screen using the saved profiles? A terminal that another copy of AL still runs keeps running there. " +
                $"{location} Saved commands are never replayed.{plan.SkippedPanes("This will skip")}",
                ConfirmRecoverScreen, ConfirmationKind.Neutral)) return;

            if (await ReadRecoveryProfileAsync() != settings || !IsCurrent())
            {
                Notify("Recovery settings or screen changed. Review again.", NoticeSeverity.Warning);
                return;
            }
            var started = 0;
            var failed = 0;
            var reasons = new HashSet<string>();
            foreach (var saved in panesToStart)
            {
                bool CanStartSaved() => IsCurrent() && saved.Session is { } link && link.OwnerGeneration != controller.Generation &&
                    !profileRecovery.Attempted(generation, link) && restoredPaneBindings.GetValueOrDefault(saved.Id) == saved &&
                    panes.GetValueOrDefault(saved.Id)?.Controller.Current is null;

                if (!CanStartSaved()) break;
                if (await StartRestoredMainProfileAsync(screen, saved.Id, CanStartSaved, folders[saved.Id],
                    reason => reasons.Add(reason)) is { } next)
                {
                    layout = next;
                    started++;
                }
                else failed++;
            }
            if (closing) return;
            var remaining = count - started - failed;
            var result = $"Started {started} of {count} planned terminals on this screen.";
            if (failed > 0) result += reasons.Count > 0 ? $" {failed} not started. {string.Join(" ", reasons)}"
                : $" {failed} could not be connected; check Overview for any newly started terminal.";
            if (remaining > 0) result += " The screen or host changed during recovery.";
            Notify(result + plan.SkippedPanes("Skipped"), failed > 0 || remaining > 0 ? NoticeSeverity.Warning : NoticeSeverity.Success);
        }
        finally { recoveringScreen = false; }
    }
}
