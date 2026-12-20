using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    internal IEnumerable<WorkspaceCommand> FailedSshCommands()
    {
        if (PrimaryViewId is Guid primaryTab && controller.Current is { Exited: true } primary &&
            sshProfiles.TryGetValue(primary.Id, out var primaryProfile))
            yield return ReconnectCommand(primaryTab, primaryTab, primary.Id, primaryProfile);

        if (displayedTab is not Guid tab || ActiveLayout is not { } layout) yield break;
        foreach (var leaf in layout.Panes)
        {
            if (panes.GetValueOrDefault(leaf.PaneId)?.Controller.Current is not { Exited: true } failed ||
                !sshProfiles.TryGetValue(failed.Id, out var profile)) continue;
            var capturedPane = leaf.PaneId;
            var capturedSession = failed.Id;
            yield return ReconnectCommand(tab, capturedPane, capturedSession, profile);
        }
    }

    private WorkspaceCommand ReconnectCommand(Guid tab, Guid target, Guid session, ConnectionProfile profile) =>
        new($"Reconnect SSH · {profile.Name}", "", () => ReconnectFailedSshAsync(tab, target, session, profile),
            $"ssh reconnect {profile.Host} {profile.User}", PaletteCategory.Session,
            Id: "ssh.reconnect", TargetId: target);

    private async Task ReconnectFailedSshAsync(Guid tab, Guid target, Guid session, ConnectionProfile captured)
    {
        if (closing || splitting || restoringMainSnapshot || importingScreen) return;
        var current = target == tab
            ? controller.Current is { Exited: true } primary && primary.Id == session
            : panes.GetValueOrDefault(target)?.Controller.Current is { Exited: true } pane && pane.Id == session;
        if (!current || !sshProfiles.TryGetValue(session, out var original) || original.Id != captured.Id) return;

        ConnectionProfile? latest;
        try { latest = await Task.Run(() => ConnectionProfileStore.Open().List().FirstOrDefault(item => item.Id == original.Id)); }
        catch (Exception failure)
        {
            controller.SetMessage($"Could not read the SSH connection profile. {failure.Message}");
            return;
        }
        if (latest is not { Protocol: ConnectionProtocol.Ssh } || !latest.IsValid())
        {
            controller.SetMessage($"SSH profile {original.Name} is unavailable. Open Connections to choose another profile.");
            return;
        }

        if (!string.Equals(SshDestinationSummary(original), SshDestinationSummary(latest), StringComparison.Ordinal))
        {
            var destination = SshDestinationSummary(latest);
            if (!await ConfirmAsync("Review SSH destination", $"This profile now targets {destination}. Reconnect to that destination?",
                    "Reconnect", ConfirmationKind.Neutral)) return;
        }

        if (closing || !sshProfiles.TryGetValue(session, out var stillOriginal) || stillOriginal != original) return;
        if (target != tab)
        {
            await ReconnectSshPaneAsync(tab, target, latest);
            return;
        }

        if (controller.Current is not { Exited: true } failedPrimary || failedPrimary.Id != session ||
            !controller.Connected || controller.Busy || PrimaryViewId != tab) return;
        var generation = controller.Generation;
        var layout = layouts.GetValueOrDefault(tab);
        if (tabs.FindView(tab)?.SessionId != session) return;
        var oldLayout = layout;
        WorkspaceLayout? reboundLayout = null;
        var creator = new SessionController();
        await using var creatorOwner = creator;
        SessionInfo? provisioned = null;
        bool installed = false;
        bool tabRebound = false;
        try
        {
            await creator.StartAsync();
            if (!creator.Connected || creator.Generation != generation || closing ||
                controller.Current is not { Exited: true } stillFailed || stillFailed.Id != session || tabs.FindView(tab)?.SessionId != session)
                return;
            await creator.CreateSshAsync(new SshDestination(latest.Host, latest.User, latest.Port), terminal.GridSize, preferredDomain);
            if (creator.Current is not { Exited: false } created)
            {
                controller.SetMessage($"Could not reconnect SSH profile {latest.Name}. Retry when the failed screen is active.");
                return;
            }
            provisioned = created;
            if (closing || controller.Current is not { Exited: true } currentFailed || currentFailed.Id != session ||
                tabs.FindView(tab)?.SessionId != session || (oldLayout is not null && layouts.GetValueOrDefault(tab) != oldLayout)) return;

            if (oldLayout is not null)
            {
                var root = Replace(oldLayout.Root, tab, created.Id);
                if (!WorkspaceLayout.TryRestore(root, oldLayout.ActivePaneId, out reboundLayout)) return;
                layouts[tab] = reboundLayout;
            }

            if (!tabs.RebindSession(tab, session, created.Id))
            {
                if (oldLayout is not null) layouts[tab] = oldLayout;
                return;
            }
            tabRebound = true;
            await controller.AttachAsync(created.Id, keepTabs: true, expectedGeneration: generation);
            if (closing || !controller.Connected || controller.Generation != generation || controller.Current?.Id != created.Id ||
                tabs.FindView(tab)?.SessionId != created.Id)
            {
                tabs.RebindSession(tab, created.Id, session);
                if (oldLayout is not null) layouts[tab] = oldLayout;
                return;
            }
            await creator.DetachAsync();
            sshProfiles.Remove(session);
            sshProfiles[created.Id] = latest;
            installed = true;
            if (reboundLayout is not null) ShowPaneLayout(reboundLayout);
            MarkMainSnapshotDirty();
            await controller.ClaimIfFreeAsync();
            if (!alcPanel.IsVisible && !tools.IsVisible) ActiveTerminal.Focus();
        }
        catch (Exception failure)
        {
            if (!closing) controller.SetMessage($"Could not reconnect SSH profile {latest.Name}. {failure.Message}");
        }
        finally
        {
            if (!installed && tabRebound)
            {
                tabs.RebindSession(tab, provisioned!.Id, session);
                if (oldLayout is not null) layouts[tab] = oldLayout;
            }
            if (!installed && provisioned is { } abandoned &&
                creator.Current is { CanWrite: true, Exited: false } active && active.Id == abandoned.Id)
                await creator.CloseAsync(active.Id, active.Epoch);
        }

        static WorkspaceNode Replace(WorkspaceNode node, Guid pane, Guid replacement) => node switch
        {
            WorkspacePane leaf when leaf.PaneId == pane => leaf with { SessionId = replacement },
            WorkspaceSplit split => split with
            {
                First = Replace(split.First, pane, replacement),
                Second = Replace(split.Second, pane, replacement)
            },
            _ => node
        };
    }
}
