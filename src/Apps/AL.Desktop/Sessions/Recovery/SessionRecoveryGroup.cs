using AL.Workspaces;

namespace AL.Desktop;

/// <summary>One confirmation across windows, with duplicate session links attempted at most once.</summary>
internal sealed class SessionRecoveryGroup(ScreenRecovery own, RecoveryProfiles profiles, IWindowLife life, INotices notices)
{
    internal static bool CanStart(IOpenWindow target, Guid screen, Guid generation) =>
        IsAvailable(target, screen, generation, target.Host.Connected, target.Host.Generation);

    internal static bool IsAvailable(IOpenWindow target, Guid screen, Guid confirmed, bool connected, Guid current) =>
        connected && confirmed == current && !target.Phases.IsClosing && !target.Phases.IsChangingLayout &&
        target.Screens.FindView(screen) is not null;

    /// <summary>
    /// Starts the ended terminals of every screen of the windows after one confirmation here, one screen after another.
    /// </summary>
    internal async Task StartEndedTerminalsAsync(IReadOnlyList<ScreenRecovery> windows)
    {
        if (windows.Any(recovery => recovery.Blocked)) return;
        if (windows.Any(recovery => !recovery.Window.Host.Connected))
        {
            notices.Post("The session host is offline. No terminal was started.", NoticeSeverity.Warning);
            return;
        }
        var shown = windows.Select(recovery => (Window: recovery, Screen: recovery.Window.Panes.DisplayedScreen)).ToArray();
        foreach (var recovery in windows) recovery.Running = true;
        try
        {
            if (await profiles.ReadRecoveryProfileAsync() is not { } settings || life.Ending) return;
            // A terminal that panes of several screens or windows show starts once.
            var seen = new HashSet<WorkspaceSessionLink>();
            var screens = new List<(ScreenRecovery Window, Guid Screen, Guid Generation, IReadOnlyList<WorkspacePaneSnapshot> Panes)>();
            var skipped = new ScreenRecoveryPlan([], 0, 0);
            foreach (var recovery in windows)
            foreach (var screen in recovery.Window.Screens.Views.Select(view => view.ViewId).ToArray())
            {
                if (!recovery.Window.Panes.Layouts.TryGetValue(screen, out var layout)) continue;
                var plan = recovery.PlanScreenProfileStarts(layout, recovery.Window.Host.Generation);
                var mine = plan.Panes.Where(pane => seen.Add(pane.Session!)).ToArray();
                if (mine.Length > 0) screens.Add((recovery, screen, recovery.Window.Host.Generation, mine));
                skipped = skipped with
                {
                    Duplicates = skipped.Duplicates + plan.Duplicates + plan.Panes.Count - mine.Length,
                    Unavailable = skipped.Unavailable + plan.Unavailable, Agents = skipped.Agents + plan.Agents
                };
            }
            var all = screens.SelectMany(screen => screen.Panes).ToArray();
            if (all.Length == 0)
            {
                notices.Post("No ended terminal can be started." + skipped.SkippedPanes("Skipped"), NoticeSeverity.Information);
                return;
            }
            if (await own.ConfirmStartsAsync(all, settings, skipped) is not { } folders) return;

            var started = 0;
            var reasons = new HashSet<string>();
            foreach (var (recovery, screen, generation, planned) in screens)
            {
                if (life.Ending) break;
                if (!CanStart(recovery.Window, screen, generation)) continue;
                await recovery.Window.Navigator.ShowScreenAsync(screen);
                if (!CanStart(recovery.Window, screen, generation) || recovery.Window.Panes.DisplayedScreen != screen) continue;
                var current = recovery.StillShown(screen, generation);
                started += await recovery.StartPlannedAsync(screen, planned, folders, () => !life.Ending && current(), reasons);
                // Another window that shows the same ended terminal must not start it a second time.
                foreach (var link in planned.Select(pane => pane.Session!)
                             .Where(link => recovery.Attempts.Attempted(generation, link)))
                foreach (var other in windows) other.Attempts.RecordAttempt(generation, link);
            }
            if (life.Ending) return;
            var result = $"Started {started} of {all.Length} planned terminals.";
            if (started < all.Length && reasons.Count > 0) result += " " + string.Join(" ", reasons);
            notices.Post(result + skipped.SkippedPanes("Skipped"),
                started < all.Length ? NoticeSeverity.Warning : NoticeSeverity.Success);
        }
        finally
        {
            try
            {
                foreach (var (recovery, before) in shown)
                    if (!recovery.Window.Phases.IsClosing && before is Guid screen && recovery.Window.Panes.DisplayedScreen != screen &&
                        recovery.Window.Screens.FindView(screen) is not null)
                        await recovery.Window.Navigator.ShowScreenAsync(screen);
            }
            finally
            {
                foreach (var recovery in windows) recovery.Running = false;
            }
        }
    }
}
