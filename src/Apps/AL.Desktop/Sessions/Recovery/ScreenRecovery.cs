using AL.Workspaces;

namespace AL.Desktop;

/// <summary>Confirms and starts only the specific saved panes that still match the active layout.</summary>
internal sealed class ScreenRecovery(IOpenWindow window, WindowNavigationState navigation, PaneIdentities identities,
    TerminalLaunch launch, RecoveryProfiles profiles, ScreenProfileRecovery profileRecovery, SavedPaneStarts starters,
    INotices notices, IDialogs dialogs)
{
    internal const string RecoverScreenCommand = "Start the ended terminals on this screen…";
    private const string ConfirmRecoverScreen = "Start terminals";
    internal bool Running { get; set; }
    internal IOpenWindow Window => window;
    internal ScreenProfileRecovery Attempts => profileRecovery;
    internal bool Blocked => Running || window.Phases.IsClosing || window.Phases.IsChangingLayout;

    internal bool CanRecoverScreen(Guid screen) => !window.Phases.IsClosing && !Running && !window.Phases.IsChangingLayout &&
        window.Host.Connected && window.Panes.DisplayedScreen == screen &&
        window.Panes.Layouts.TryGetValue(screen, out var layout) && PlanScreenProfileStarts(layout, window.Host.Generation).Panes.Count > 0;

    private HashSet<Guid> RunningTerminals() =>
        window.Host.Sessions.Where(session => !session.Exited).Select(session => session.Id).ToHashSet();

    internal ScreenRecoveryPlan PlanScreenProfileStarts(WorkspaceLayout layout, Guid generation) =>
        profileRecovery.Plan(layout, generation, RunningTerminals(), launch.OfferedShells, identities.Saved,
            id => window.Panes.Views.GetValueOrDefault(id)?.Controller.Current is not null);

    // True while the screen, the host and the displayed layout are the ones that the person confirmed.
    internal Func<bool> StillShown(Guid screen, Guid generation)
    {
        var revision = navigation.Revision;
        return () => !window.Phases.IsClosing && !window.Phases.IsReceivingScreens && window.Host.Connected &&
            window.Panes.DisplayedScreen == screen && navigation.Revision == revision && window.Host.Generation == generation;
    }

    internal async Task RecoverScreenAsync(Guid screen)
    {
        if (!CanRecoverScreen(screen)) return;
        var generation = window.Host.Generation;
        var layout = window.Panes.Layouts[screen];
        var plan = PlanScreenProfileStarts(layout, generation);
        var current = StillShown(screen, generation);
        bool IsCurrent() => current() && ReferenceEquals(window.Panes.Layouts.GetValueOrDefault(screen), layout);

        Running = true;
        try
        {
            if (await profiles.ReadRecoveryProfileAsync() is not { } settings || !IsCurrent()) return;
            if (await ConfirmStartsAsync(plan.Panes, settings, plan) is not { } folders) return;
            if (!IsCurrent())
            {
                notices.Post("The screen changed. Review again.", NoticeSeverity.Warning);
                return;
            }
            var reasons = new HashSet<string>();
            var started = await StartPlannedAsync(screen, plan.Panes, folders, current, reasons);
            if (window.Phases.IsClosing) return;
            var result = $"Started {started} of {plan.Panes.Count} planned terminals on this screen.";
            if (started < plan.Panes.Count) result += reasons.Count > 0 ? " " + string.Join(" ", reasons)
                : " Check Explorer for any newly started terminal.";
            notices.Post(result + plan.SkippedPanes("Skipped"),
                started < plan.Panes.Count ? NoticeSeverity.Warning : NoticeSeverity.Success);
        }
        finally { Running = false; }
    }

    /// <summary>The folder of each pane, once the person agreed. Null when nothing should start.</summary>
    internal async Task<IReadOnlyDictionary<Guid, string>?> ConfirmStartsAsync(IReadOnlyList<WorkspacePaneSnapshot> planned,
        SessionRecoveryProfile settings, ScreenRecoveryPlan skipped)
    {
        var folders = new Dictionary<Guid, string>();
        foreach (var pane in planned)
            folders[pane.Id] = await TerminalFolders.ResolveAsync(pane.Session, settings.Folder);
        if (window.Phases.IsClosing) return null;
        var location = settings.Folder.Length > 0 ? $" Start in {settings.Folder}." :
            folders.Values.All(string.IsNullOrEmpty) ? "" :
            " Check these folders suggested by terminal output.\n" + string.Join("\n", planned.Select((pane, i) =>
                $"{i + 1}. {WorkspaceStyle.ProfileLabel(pane.ProfileId)} · {(folders[pane.Id].Length == 0 ? "Default" : folders[pane.Id])}")) + "\n";
        var terminals = planned.Count == 1 ? "1 new terminal" : $"{planned.Count} new terminals";
        if (!await dialogs.ConfirmAsync($"Start {terminals}?",
            "A terminal that another copy of AL still runs keeps running there. Earlier commands are not run again." +
            location + skipped.SkippedPanes("This will skip"), ConfirmRecoverScreen, ConfirmationKind.Neutral)) return null;

        if (await profiles.ReadRecoveryProfileAsync() == settings) return folders;
        if (!window.Phases.IsClosing) notices.Post("The settings changed. Review again.", NoticeSeverity.Warning);
        return null;
    }

    /// <summary>Starts the planned panes of the displayed screen and returns how many started.</summary>
    internal async Task<int> StartPlannedAsync(Guid screen, IReadOnlyList<WorkspacePaneSnapshot> planned,
        IReadOnlyDictionary<Guid, string> folders, Func<bool> current, HashSet<string> reasons)
    {
        var generation = window.Host.Generation;
        var layout = window.Panes.Layouts.GetValueOrDefault(screen);
        var started = 0;
        foreach (var saved in planned)
        {
            bool CanStartSaved() => current() && ReferenceEquals(window.Panes.Layouts.GetValueOrDefault(screen), layout) &&
                saved.Session is { } link &&
                (link.OwnerGeneration != window.Host.Generation || !RunningTerminals().Contains(link.SessionId)) &&
                !profileRecovery.Attempted(generation, link) && identities.Saved.GetValueOrDefault(saved.Id) == saved &&
                window.Panes.Views.GetValueOrDefault(saved.Id)?.Controller.Current is null;

            if (!CanStartSaved()) break;
            if (await starters.StartRestoredMainProfileAsync(screen, saved.Id, CanStartSaved, folders[saved.Id],
                reason => reasons.Add(reason)) is not { } next) continue;
            layout = next;
            started++;
        }
        return started;
    }

    internal async Task StartSingleSavedProfileAsync(Guid tab, Guid pane)
    {
        var revision = navigation.Revision;
        var generation = window.Host.Generation;
        bool Current() => !window.Phases.IsClosing && navigation.Revision == revision && window.Host.Generation == generation &&
            window.Panes.DisplayedScreen == tab && !Running;
        if (!Current() || await profiles.ReadRecoveryProfileAsync() is not { } settings || !Current()) return;
        if (!identities.Saved.TryGetValue(pane, out var saved) || saved.ConnectionProfileId is not null) return;
        var folder = await TerminalFolders.ResolveAsync(saved.Session, settings.Folder);
        var hint = settings.Folder.Length == 0 ? "Check this folder suggested by terminal output. " : "";
        if (!Current() || folder.Length > 0 && !await dialogs.ConfirmAsync("Start saved profile?",
            $"{hint}Start a new shell in {folder}? A terminal that another copy of AL still runs keeps running there.", "Start profile", ConfirmationKind.Neutral)) return;
        if (Current() && await profiles.ReadRecoveryProfileAsync() == settings && Current())
            await starters.StartRestoredMainProfileAsync(tab, pane, () => Current() && identities.Saved.GetValueOrDefault(pane) == saved, folder);
    }
}
