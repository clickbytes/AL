using AL.Workspaces;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private const string RecoverScreenCommand = "Start the ended terminals on this screen…";
    private const string ConfirmRecoverScreen = "Start terminals";
    private readonly ScreenProfileRecovery profileRecovery = new();
    private bool recoveringScreen;

    private bool CanRecoverScreen(Guid screen) => !closing && !recoveringScreen && !splitting &&
        !restoringMainSnapshot && !importingScreen && controller.Connected && displayedTab == screen &&
        layouts.TryGetValue(screen, out var layout) && PlanScreenProfileStarts(layout, controller.Generation).Panes.Count > 0;

    private HashSet<Guid> RunningTerminals() =>
        controller.Sessions.Where(session => !session.Exited).Select(session => session.Id).ToHashSet();

    private ScreenRecoveryPlan PlanScreenProfileStarts(WorkspaceLayout layout, Guid generation) =>
        profileRecovery.Plan(layout, generation, RunningTerminals(), OfferedShells, restoredPaneBindings,
            id => panes.GetValueOrDefault(id)?.Controller.Current is not null);

    // True while the screen, the host and the displayed layout are the ones that the person confirmed.
    private Func<bool> StillShown(Guid screen, Guid generation)
    {
        var revision = navigation.Revision;
        return () => !closing && !restoringMainSnapshot && !importingScreen && controller.Connected &&
            displayedTab == screen && navigation.Revision == revision && controller.Generation == generation;
    }

    private async Task RecoverScreenAsync(Guid screen)
    {
        if (!CanRecoverScreen(screen)) return;
        var generation = controller.Generation;
        var layout = layouts[screen];
        var plan = PlanScreenProfileStarts(layout, generation);
        var current = StillShown(screen, generation);
        bool IsCurrent() => current() && ReferenceEquals(layouts.GetValueOrDefault(screen), layout);

        recoveringScreen = true;
        try
        {
            if (await ReadRecoveryProfileAsync() is not { } settings || !IsCurrent()) return;
            if (await ConfirmStartsAsync(plan.Panes, settings, plan) is not { } folders) return;
            if (!IsCurrent())
            {
                Notify("The screen changed. Review again.", NoticeSeverity.Warning);
                return;
            }
            var reasons = new HashSet<string>();
            var started = await StartPlannedAsync(screen, plan.Panes, folders, current, reasons);
            if (closing) return;
            var result = $"Started {started} of {plan.Panes.Count} planned terminals on this screen.";
            if (started < plan.Panes.Count) result += reasons.Count > 0 ? " " + string.Join(" ", reasons)
                : " Check Explorer for any newly started terminal.";
            Notify(result + plan.SkippedPanes("Skipped"),
                started < plan.Panes.Count ? NoticeSeverity.Warning : NoticeSeverity.Success);
        }
        finally { recoveringScreen = false; }
    }

    /// <summary>The folder of each pane, once the person agreed. Null when nothing should start.</summary>
    private async Task<IReadOnlyDictionary<Guid, string>?> ConfirmStartsAsync(IReadOnlyList<WorkspacePaneSnapshot> planned,
        SessionRecoveryProfile settings, ScreenRecoveryPlan skipped)
    {
        var folders = new Dictionary<Guid, string>();
        foreach (var pane in planned)
            folders[pane.Id] = await TerminalFolders.ResolveAsync(pane.Session, settings.Folder);
        if (closing) return null;
        var location = settings.Folder.Length > 0 ? $" Start in {settings.Folder}." :
            folders.Values.All(string.IsNullOrEmpty) ? "" :
            " Check these folders suggested by terminal output.\n" + string.Join("\n", planned.Select((pane, i) =>
                $"{i + 1}. {ShellName(pane.ProfileId)} · {(folders[pane.Id].Length == 0 ? "Default" : folders[pane.Id])}")) + "\n";
        var terminals = planned.Count == 1 ? "1 new terminal" : $"{planned.Count} new terminals";
        if (!await ConfirmAsync($"Start {terminals}?",
            "A terminal that another copy of AL still runs keeps running there. Earlier commands are not run again." +
            location + skipped.SkippedPanes("This will skip"), ConfirmRecoverScreen, ConfirmationKind.Neutral)) return null;

        if (await ReadRecoveryProfileAsync() == settings) return folders;
        if (!closing) Notify("The settings changed. Review again.", NoticeSeverity.Warning);
        return null;
    }

    /// <summary>Starts the planned panes of the displayed screen and returns how many started.</summary>
    private async Task<int> StartPlannedAsync(Guid screen, IReadOnlyList<WorkspacePaneSnapshot> planned,
        IReadOnlyDictionary<Guid, string> folders, Func<bool> current, HashSet<string> reasons)
    {
        var generation = controller.Generation;
        var layout = layouts.GetValueOrDefault(screen);
        var started = 0;
        foreach (var saved in planned)
        {
            bool CanStartSaved() => current() && ReferenceEquals(layouts.GetValueOrDefault(screen), layout) &&
                saved.Session is { } link &&
                (link.OwnerGeneration != controller.Generation || !RunningTerminals().Contains(link.SessionId)) &&
                !profileRecovery.Attempted(generation, link) && restoredPaneBindings.GetValueOrDefault(saved.Id) == saved &&
                panes.GetValueOrDefault(saved.Id)?.Controller.Current is null;

            if (!CanStartSaved()) break;
            if (await StartRestoredMainProfileAsync(screen, saved.Id, CanStartSaved, folders[saved.Id],
                reason => reasons.Add(reason)) is not { } next) continue;
            layout = next;
            started++;
        }
        return started;
    }
}
