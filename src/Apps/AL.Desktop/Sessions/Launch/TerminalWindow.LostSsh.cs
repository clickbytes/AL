using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Threading;

namespace AL.Desktop;

// A pane whose SSH connection dropped becomes what a restored SSH pane without its process is.
internal sealed partial class TerminalWindow
{
    private bool lostSshQueued;
    private readonly HashSet<Guid> askedSshEnds = [];

    // Called by every refresh. An output reader reports a lost connection; a screen nobody reads only shows an exit.
    private void WatchLostSsh()
    {
        if (closing || lostSshQueued || !controller.ConnectionDropped &&
            !panes.Values.Any(pane => pane.Controller.ConnectionDropped) && UnreadSshScreens().Length == 0) return;
        lostSshQueued = true;
        Dispatcher.UIThread.Post(() => _ = UiCommand.RunAsync(KeepLostSshAsync, "Keep lost SSH connection"));
    }

    private WorkspaceTab[] UnreadSshScreens() => [.. tabs.Views.Where(tab => !tab.IsRestored &&
        tab.SessionId != controller.Current?.Id && !askedSshEnds.Contains(tab.SessionId) &&
        controller.Sessions.Any(item => item.Id == tab.SessionId && item is { Shell: "ssh", Exited: true }))];

    private async Task KeepLostSshAsync()
    {
        // A change of the layout in progress ends first.
        while (!closing && (splitting || importingScreen || restoringMainSnapshot || controller.Busy))
            await Task.Delay(100);
        lostSshQueued = false;
        if (closing) return;

        if (controller is { ConnectionDropped: true, Current: { } primary })
        {
            var kept = tabs.FindSession(primary.Id) is { } tab &&
                KeepLostPane(tab.ViewId, tab.ViewId, primary.Id, controller.Generation, controller.Frame);
            var typing = terminal.IsFocused;
            // Only now: a refresh before this would give the attached session a new screen.
            controller.ReleaseDropped();
            if (kept) SayConnectionEnded();
            if (kept && typing) ActiveTerminal.Focus();
        }
        foreach (var (id, view) in panes.ToArray())
        {
            if (view.Controller is not { ConnectionDropped: true, Current: { } session }) continue;
            var screen = layouts.FirstOrDefault(pair => pair.Value.Panes.Any(leaf => leaf.PaneId == id)).Key;
            if (screen != Guid.Empty &&
                KeepLostPane(screen, id, session.Id, view.Controller.Generation, view.Controller.Frame))
                SayConnectionEnded();
        }
        foreach (var tab in UnreadSshScreens())
        {
            askedSshEnds.Add(tab.SessionId);
            var generation = controller.Generation;
            var last = await controller.ReadEndedSshAsync(tab.SessionId);
            if (closing || last?.EndReason != SessionErrorCodes.SshTransportFailure || tabs.FindView(tab.ViewId) != tab ||
                !KeepLostPane(tab.ViewId, tab.ViewId, tab.SessionId, generation, last.Frame)) continue;
            SayConnectionEnded();
        }
    }

    private void SayConnectionEnded()
    {
        navigation.Invalidate();
        Notify("SSH exited with code 255. Reconnect if the connection dropped.", NoticeSeverity.Warning);
    }

    // Changes only the state of the window. The caller refreshes it.
    private bool KeepLostPane(Guid screen, Guid pane, Guid session, Guid generation, TerminalFrame? picture)
    {
        if (!layouts.TryGetValue(screen, out var layout) &&
            !WorkspaceLayout.TryRestore(new WorkspacePane(pane, session), pane, out layout)) return false;
        if (!layout.TryUnbind(pane, session, out var next)) return false;

        var old = panes.GetValueOrDefault(pane);
        var saved = restoredPaneBindings.GetValueOrDefault(pane);
        var ssh = sshProfiles.GetValueOrDefault(session);
        var font = old is not null ? old.FontSizeOverride : fontSizes.TryGetValue(pane, out var size) ? size : null;
        var destination = ssh is null || saved?.ConnectionProfileId == ssh.Id && saved.ConnectionDestination is not null
            ? saved?.ConnectionDestination : SshDestinationSummary(ssh);
        var link = generation == Guid.Empty ? saved?.Session : new WorkspaceSessionLink(generation, session);
        var binding = new WorkspacePaneSnapshot(pane, WindowRestorePlanner.NormalizeProfile("ssh"),
            saved?.WorkingDirectoryId, font, link, paneNames.GetValueOrDefault(pane),
            ssh?.Id ?? saved?.ConnectionProfileId, destination);

        var leaf = new WorkspacePane(pane, null);
        var view = new WorkspacePaneView(leaf, ActivateWorkspacePane, committedTheme);
        view.SetFontSize(font ?? settings.TerminalFontSize, font.HasValue);
        ConfigurePaneMenu(leaf, view);
        restoredPaneBindings[pane] = binding;
        view.SetDisplayName(binding.DisplayName);
        view.ShowLostConnection(picture);
        // The session is gone, so there is nothing to retry.
        AddRecoveryActions(screen, pane, view, binding with { Session = null });

        if (old is not null)
        {
            ReplaceRecoveredPane(screen, pane, next, old, view);
            _ = UiCommand.RunAsync(() => old.DisposeAsync().AsTask(), "Release lost SSH pane");
        }
        else
        {
            layouts[screen] = next;
            panes[pane] = view;
            view.Controller.Changed += RefreshActivePane;
            tabs.KeepLayoutWithoutPrimary(screen);
            if (displayedTab == screen) navigation.RestoredScreen = screen;
        }
        MarkMainSnapshotDirty();
        return true;
    }
}
