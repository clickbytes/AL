using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private async Task LaunchSshProfileAsync(ConnectionProfile profile, WorkspaceAxis? split)
    {
        if (closing || profile.Protocol != ConnectionProtocol.Ssh || !profile.IsValid() ||
            !controller.Connected || controller.Busy || splitting || openingScreen)
        {
            if (!closing) controller.SetMessage("The SSH profile is unavailable or invalid.");
            return;
        }

        var destination = new SshDestination(profile.Host, profile.User, profile.Port);
        if (split is { } axis)
        {
            if (displayedTab is not Guid tab || ActiveLayout is not { } layout ||
                layout.Panes.Count >= WorkspaceLayout.MaximumPanes)
            {
                controller.SetMessage("Open a screen with room for another pane before splitting.");
                return;
            }
            var generation = controller.Generation;
            var revision = navigation.Revision;
            var domain = preferredDomain;
            bool Current() => !closing && controller.Connected && controller.Generation == generation &&
                displayedTab == tab && navigation.Revision == revision && ActiveLayout == layout && preferredDomain == domain;

            splitting = true;
            try
            {
                await using var operation = new PaneSplitOperation(layout, axis, generation, "", domain, destination);
                var next = await operation.PrepareAsync(Current,
                    leaf => new WorkspacePaneView(leaf, ActivateWorkspacePane, committedTheme) { ExpectedGeneration = generation },
                    message => { if (!closing) controller.SetMessage(message); });
                if (next is null || !Current() || operation.Install(paneState, next, ConfigurePaneMenu) is not { } pane) return;
                pane.Controller.Changed += RefreshActivePane;
                if (pane.Controller.Current is { } attached) sshProfiles[attached.Id] = profile;
                ShowPaneLayout(next);
                if (displayedTab != tab || panes.GetValueOrDefault(pane.PaneId) != pane) return;
                ActivateWorkspacePane(pane.PaneId);
                await pane.Controller.ClaimIfFreeAsync();
                if (!closing) await tools.ReturnToTerminalAsync();
                if (!closing && displayedTab == tab && ActivePane == pane) pane.FocusTerminal();
            }
            finally { splitting = false; }
            return;
        }

        openingScreen = true;
        RefreshScreenLaunchFeedback();
        try
        {
            if (!await tools.ReturnToTerminalAsync()) return;
            ClearRestoredSelection();
            var created = await controller.CreateSshAsync(destination, terminal.GridSize, preferredDomain, keepTabs: true);
            if (created is null || closing || !controller.Connected || controller.Current?.Id != created.Id)
            {
                if (!closing) controller.SetMessage("The SSH session could not be attached to a screen.");
                return;
            }
            sshProfiles[created.Id] = profile;
            await controller.ClaimIfFreeAsync();
        }
        finally
        {
            openingScreen = false;
            if (!closing) RefreshScreenLaunchFeedback();
        }
        if (!alcPanel.IsVisible && !tools.IsVisible) ActiveTerminal.Focus();
    }

    internal async Task ReconnectSshPaneAsync(Guid tab, Guid pane, ConnectionProfile profile)
    {
        if (closing || splitting || importingScreen || restoringMainSnapshot || controller.Busy ||
            profile.Protocol != ConnectionProtocol.Ssh || !profile.IsValid() ||
            !panes.TryGetValue(pane, out var old) || !layouts.TryGetValue(tab, out var layout) ||
            !layout.Panes.Any(leaf => leaf.PaneId == pane)) return;

        var generation = controller.Generation;
        var domain = preferredDomain;
        bool Current() => !closing && controller.Connected && controller.Generation == generation &&
            layouts.GetValueOrDefault(tab) == layout && panes.GetValueOrDefault(pane) == old &&
            preferredDomain == domain;

        splitting = true;
        await using var creator = new SessionController();
        WorkspacePaneView? attempt = null;
        SessionInfo? created = null;
        bool installed = false;
        try
        {
            await creator.StartAsync();
            if (!creator.Connected || creator.Generation != generation || !Current()) return;
            await creator.CreateSshAsync(new SshDestination(profile.Host, profile.User, profile.Port),
                (80, 24), domain);
            if (creator.Current is not { Exited: false } session)
            {
                controller.SetMessage(string.IsNullOrWhiteSpace(creator.Message)
                    ? $"Could not reconnect SSH profile {profile.Name}." : creator.Message);
                return;
            }
            if (!Current()) return;
            created = session;

            var replacement = new WorkspacePane(pane, session.Id);
            var nextRoot = Replace(layout.Root, pane, session.Id);
            if (!WorkspaceLayout.TryRestore(nextRoot, layout.ActivePaneId, out var next)) return;
            attempt = new WorkspacePaneView(replacement, ActivateWorkspacePane, committedTheme)
                { ExpectedGeneration = generation };
            await attempt.ConnectAsync();
            if (!Current() || attempt.Controller.Generation != generation ||
                attempt.Controller.Current is not { Exited: false } attached || attached.Id != session.Id) return;

            attempt.SetFontSize(old.Terminal.TerminalFontSize, old.FontSizeOverride.HasValue);
            ConfigurePaneMenu(replacement, attempt);
            var installedView = attempt;
            ReplaceRecoveredPane(tab, pane, next, old, attempt);
            attempt = null;
            if (layout.Panes.First(leaf => leaf.PaneId == pane).SessionId is Guid oldSession)
                sshProfiles.Remove(oldSession);
            sshProfiles[session.Id] = profile;
            installed = true;
            await creator.DetachAsync();
            await old.DisposeAsync();
            MarkMainSnapshotDirty();
            if (displayedTab == tab)
            {
                ActivateWorkspacePane(pane);
                await installedView.Controller.ClaimIfFreeAsync();
                if (!closing) await tools.ReturnToTerminalAsync();
                ActiveTerminal.Focus();
            }
        }
        catch (Exception failure)
        {
            if (!closing) controller.SetMessage($"Could not reconnect SSH profile {profile.Name}. {failure.Message}");
        }
        finally
        {
            if (attempt is not null) await attempt.DisposeAsync();
            if (!installed && created is { } abandoned &&
                creator.Current is { CanWrite: true, Exited: false } active && active.Id == abandoned.Id)
                await creator.CloseAsync(active.Id, active.Epoch);
            splitting = false;
        }

        static WorkspaceNode Replace(WorkspaceNode node, Guid paneId, Guid sessionId) => node switch
        {
            WorkspacePane leaf when leaf.PaneId == paneId => leaf with { SessionId = sessionId },
            WorkspaceSplit split => split with
            {
                First = Replace(split.First, paneId, sessionId),
                Second = Replace(split.Second, paneId, sessionId)
            },
            _ => node
        };
    }
}
