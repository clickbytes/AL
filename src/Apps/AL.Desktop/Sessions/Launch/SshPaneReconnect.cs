using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>Owns the new SSH session until a replacement pane or its exit screen takes over.</summary>
internal sealed class SshPaneReconnect(SessionController host, WindowPhases phases, IWindowLife life, IPanes panes,
    LaunchDefaults defaults, IActivity activity, INotices notices, SshPanePlacement placement)
{
    internal async Task ReconnectAsync(Guid tab, Guid pane, ConnectionProfile profile, SshPaneActions actions)
    {
        if (life.Ending || phases.IsChangingLayout || host.Busy ||
            profile.Protocol != ConnectionProtocol.Ssh || !profile.IsValid() ||
            !panes.Views.TryGetValue(pane, out var old) || !panes.Layouts.TryGetValue(tab, out var layout) ||
            !layout.Panes.Any(leaf => leaf.PaneId == pane)) return;

        using var phase = phases.Enter(WindowPhase.Splitting, notices.Refuse);
        if (phase is null) return;
        var generation = host.Generation;
        var domain = defaults.Domain;
        bool Current() => !life.Ending && host.Connected && host.Generation == generation &&
            panes.Layouts.TryGetValue(tab, out var now) && now.Panes.Any(leaf => leaf.PaneId == pane) &&
            panes.Views.GetValueOrDefault(pane) == old && defaults.Domain == domain;

        using var busy = activity.Begin($"Reconnecting SSH · {profile.Name}…");
        using var local = old.Header.Activity.Begin("Reconnecting SSH…");
        await using var creator = new SessionController();
        using var reports = new ForwardedReports(creator, actions.Report);
        Pane? attempt = null;
        var lease = new SshSessionLease(() => creator.Current, (id, epoch) => creator.CloseAsync(id, epoch));
        bool failed = false;
        try
        {
            await creator.StartAsync();
            if (!creator.Connected || creator.Generation != generation || !Current()) return;
            if (await creator.CreateSshAsync(new SshDestination(profile.Host, profile.User, profile.Port),
                (80, 24), domain) is not { } session)
            {
                notices.Post(string.IsNullOrWhiteSpace(creator.Message)
                    ? $"Could not reconnect SSH profile {profile.Name}." : creator.Message, NoticeSeverity.Failure);
                return;
            }
            lease.Created(session);
            if (!Current()) return;

            var replacement = new WorkspacePane(pane, session.Id);
            attempt = actions.Create(replacement, generation);
            await attempt.ConnectAsync();
            if (attempt.Controller.Current is not { Exited: false } && Current() &&
                await creator.ReadEndAsync(session.Id) is { } end)
            {
                lease.Shown();
                placement.Remember(session.Id, profile);
                actions.ShowEnd(tab, pane, session, generation, end);
                return;
            }
            if (attempt.Refusal is { } unreached) notices.Post(unreached, NoticeSeverity.Failure);
            if (!Current() || attempt.Controller.Generation != generation ||
                attempt.Controller.Current is not { Exited: false } attached || attached.Id != session.Id) return;
            if (SshPaneRebind.Apply(panes.Layouts[tab], pane, session.Id) is not { } next) return;

            attempt.SetFontSize(old.Terminal.TerminalFontSize, old.FontSizeOverride.HasValue);
            actions.Configure(replacement, attempt);
            var installed = attempt;
            actions.Replace(tab, pane, next, old, attempt);
            attempt = null;
            placement.Remember(session.Id, profile, layout.Panes.First(leaf => leaf.PaneId == pane).SessionId);
            lease.Shown();
            await creator.DetachAsync();
            await old.DisposeAsync();
            await placement.FollowAsync(tab, pane, next, layout, installed);
        }
        catch (Exception failure)
        {
            failed = true;
            if (!life.Ending) notices.Post($"Could not reconnect SSH profile {profile.Name}. {failure.Message}",
                NoticeSeverity.Failure);
        }
        finally
        {
            if (attempt is not null) await attempt.DisposeAsync();
            if (await lease.CloseAbandonedAsync() && !life.Ending && !failed)
                notices.Post("The reconnected SSH terminal could not be shown in its pane and was closed.", NoticeSeverity.Failure);
        }
    }
}
