using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private async Task LaunchSshProfileAsync(ConnectionProfile profile, WorkspaceAxis? split)
    {
        if (closing || profile.Protocol != ConnectionProtocol.Ssh || !profile.IsValid() ||
            !controller.Connected || controller.Busy || Phases.IsRearranging || Phases.IsOpeningScreen)
        {
            if (!closing) Notify("The SSH profile is unavailable or invalid.", NoticeSeverity.Warning);
            return;
        }

        var destination = new SshDestination(profile.Host, profile.User, profile.Port);
        if (split is { } axis)
        {
            if (CaptureSplit(axis) is not { } target)
            {
                Notify(NoRoomToSplit, NoticeSeverity.Warning);
                return;
            }
            await SplitAsync(target, PaneSplitStart.Ssh(destination, target.Domain), Refuse,
                pane => { if (pane.Controller.Current is { } attached) sshProfiles[attached.Id] = profile; });
            return;
        }

        using var opening = Phases.Enter(WindowPhase.OpeningScreen, Refuse);
        if (opening is null) return;
        RefreshScreenLaunchFeedback();
        try
        {
            tools.ReturnToTerminal();
            ClearRestoredSelection();
            var created = await controller.CreateSshAsync(destination, terminal.GridSize, preferredDomain, keepTabs: true);
            if (created is null || closing || !controller.Connected || controller.Current?.Id != created.Id)
            {
                if (!closing) Notify("The SSH terminal could not be attached to a screen.", NoticeSeverity.Failure);
                return;
            }
            sshProfiles[created.Id] = profile;
            await controller.ClaimIfFreeAsync();
        }
        finally
        {
            opening.Dispose();
            if (!closing) RefreshScreenLaunchFeedback();
        }
        if (!alcPanel.IsVisible && !tools.IsVisible) ActiveTerminal.Focus();
    }

    internal async Task ReconnectSshPaneAsync(Guid tab, Guid pane, ConnectionProfile profile)
    {
        if (closing || Phases.IsChangingLayout || controller.Busy ||
            profile.Protocol != ConnectionProtocol.Ssh || !profile.IsValid() ||
            !panes.TryGetValue(pane, out var old) || !layouts.TryGetValue(tab, out var layout) ||
            !layout.Panes.Any(leaf => leaf.PaneId == pane)) return;

        using var phase = Phases.Enter(WindowPhase.Splitting, Refuse);
        if (phase is null) return;
        var generation = controller.Generation;
        var domain = preferredDomain;
        bool Current() => !closing && controller.Connected && controller.Generation == generation &&
            layouts.TryGetValue(tab, out var now) && now.Panes.Any(leaf => leaf.PaneId == pane) &&
            panes.GetValueOrDefault(pane) == old && preferredDomain == domain;

        using var activity = statusBar.Activity.Begin($"Reconnecting SSH · {profile.Name}…");
        using var local = old.Header.Activity.Begin("Reconnecting SSH…");
        await using var creator = new SessionController();
        using var reports = new ForwardedReports(creator, ReportFromTerminal);
        WorkspacePaneView? attempt = null;
        var lease = new SshSessionLease(() => creator.Current, (id, epoch) => creator.CloseAsync(id, epoch));
        bool failed = false;
        try
        {
            await creator.StartAsync();
            if (!creator.Connected || creator.Generation != generation || !Current()) return;
            if (await creator.CreateSshAsync(new SshDestination(profile.Host, profile.User, profile.Port),
                (80, 24), domain) is not { } session)
            {
                Notify(string.IsNullOrWhiteSpace(creator.Message)
                    ? $"Could not reconnect SSH profile {profile.Name}." : creator.Message, NoticeSeverity.Failure);
                return;
            }
            // Own the session before anything can abandon it.
            lease.Created(session);
            if (!Current()) return;

            var replacement = new WorkspacePane(pane, session.Id);
            attempt = new WorkspacePaneView(replacement, ActivateWorkspacePane, committedTheme, inputScopes)
                { ExpectedGeneration = generation };
            await attempt.ConnectAsync();
            // The connection can be lost at any moment. The pane then says how.
            if (attempt.Controller.Current is not { Exited: false } && Current() &&
                await creator.ReadEndAsync(session.Id) is { } end)
            {
                lease.Shown();
                sshProfiles[session.Id] = profile;
                ShowPaneEnd(tab, pane, session, generation, end, end.Frame);
                return;
            }
            if (!Current() || attempt.Controller.Generation != generation ||
                attempt.Controller.Current is not { Exited: false } attached || attached.Id != session.Id) return;
            if (SshPaneRebind.Apply(layouts[tab], pane, session.Id) is not { } next) return;

            attempt.SetFontSize(old.Terminal.TerminalFontSize, old.FontSizeOverride.HasValue);
            ConfigurePaneMenu(replacement, attempt);
            var installedView = attempt;
            ReplaceRecoveredPane(tab, pane, next, old, attempt);
            attempt = null;
            if (layout.Panes.First(leaf => leaf.PaneId == pane).SessionId is Guid oldSession)
                sshProfiles.Remove(oldSession);
            sshProfiles[session.Id] = profile;
            lease.Shown();
            await creator.DetachAsync();
            await old.DisposeAsync();
            MarkMainSnapshotDirty();
            if (displayedTab == tab)
            {
                // Keep the pane that the user moved to while SSH connected.
                var follow = next.ActivePaneId == pane || next.ActivePaneId == layout.ActivePaneId;
                if (follow) ActivateWorkspacePane(pane);
                await installedView.Controller.ClaimIfFreeAsync();
                if (follow)
                {
                    if (!closing) tools.ReturnToTerminal();
                    ActiveTerminal.Focus();
                }
            }
        }
        catch (Exception failure)
        {
            failed = true;
            if (!closing) Notify($"Could not reconnect SSH profile {profile.Name}. {failure.Message}", NoticeSeverity.Failure);
        }
        finally
        {
            if (attempt is not null) await attempt.DisposeAsync();
            if (await lease.CloseAbandonedAsync() && !closing && !failed)
                Notify("The reconnected SSH terminal could not be shown in its pane and was closed.", NoticeSeverity.Failure);
            phase.Dispose();
        }
    }
}
