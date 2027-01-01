using AL.Session.Contracts;
using AL.Workspaces;

namespace AL.Desktop;

// Reopen closed screen: the same split shape, names and marker. A terminal that runs is attached again, a shell that
// ended starts again from its saved profile, and every other pane says what it can do.
internal sealed partial class TerminalWindow
{
    private readonly ClosedScreens closedScreens = new();

    private string? ReopenBlocker => closedScreens.Count == 0 ? "No screen was closed in this window."
        : tabs.Views.Count >= ScreenLimit ? $"This window has {ScreenLimit} screens. Close one first." : null;

    // Taken before a close, while the terminals of the screen still run.
    private WorkspaceTabSnapshot? CaptureScreen(Guid screen)
    {
        var window = CaptureMainWindow();
        return snapshotMap.SavedId(screen) is Guid saved ? window?.Tabs.FirstOrDefault(tab => tab.Id == saved) : null;
    }

    private void RememberClosed(Guid screen, WorkspaceTabSnapshot? captured)
    {
        if (captured is not null && tabs.FindView(screen) is null) closedScreens.Add(captured);
    }

    private async Task ReopenClosedScreenAsync()
    {
        if (ReopenBlocker is not null || closing || closingPanes || Phases.IsChangingLayout || controller.Busy) return;
        using var importing = Phases.Enter(WindowPhase.ImportingScreen, Refuse);
        if (importing is null || closedScreens.Take() is not { } saved) return;
        using var reopening = statusBar.Activity.Begin("Reopening screen…");
        PendingRestoredScreen? staged = null;
        var installed = false;
        try
        {
            tools.ReturnToTerminal();
            if (controller.Connected) await controller.RefreshListAsync();
            var info = new WorkspaceSnapshotInfo(Guid.NewGuid(), Workspace.Id, DateTimeOffset.UtcNow, null,
                WorkspaceSnapshotKind.Automatic, WorkspaceSnapshot.CurrentSchemaVersion);
            var window = new WorkspaceWindowSnapshot(Guid.NewGuid(), WorkspaceWindowMode.Normal, null, saved.Id, [saved]);
            var plans = PlanMainRestore(new WorkspaceSnapshot(info, [window]), null);
            staged = await CreateRestoredScreenAsync(saved, plans, preserveIds: false);
            if (closing) return;
            InstallRestoredScreen(staged);
            installed = true;
            await SelectViewAsync(staged.ViewId);
            await AttachRestoredScreenAsync(staged, allowPlaceholder: true);
            if (!closing)
                await RestoredControl.ClaimAsync(staged.Panes.Keys.Select(id => panes.GetValueOrDefault(id))
                    .OfType<WorkspacePaneView>().Select(view => (view.Controller, view == ActivePane)));
        }
        catch (Exception failure) when (IsMainSnapshotFailure(failure) ||
            failure is TimeoutException or OperationCanceledException)
        {
            if (!closing) Notify($"Could not reopen the screen. {failure.Message}", NoticeSeverity.Failure);
        }
        finally
        {
            importing.Dispose();
            if (!closing) Refresh();
            if (!installed)
            {
                closedScreens.Add(saved);
                if (staged is not null) await WindowRestoreAdapter.DisposeAsync(staged);
            }
        }
        if (!installed || closing) return;
        MarkMainSnapshotDirty();
        await StartClosedPanesAsync(staged!.ViewId);
    }

    private async Task StartClosedPanesAsync(Guid screen)
    {
        if (!layouts.TryGetValue(screen, out var layout)) return;
        var folder = (await ReadRecoveryProfileAsync())?.Folder ?? "";
        foreach (var leaf in layout.Panes.Where(leaf => leaf.SessionId is null).ToArray())
        {
            if (closing || !restoredPaneBindings.TryGetValue(leaf.PaneId, out var saved)) continue;
            // Only a shell starts by itself: no agent, no connection and no tool.
            var shell = saved.ConnectionProfileId is null && saved.ProfileId != "generic";
            if (shell && controller.Connected &&
                await StartRestoredMainProfileAsync(screen, leaf.PaneId, folder: folder) is not null) continue;
            ShowNotStarted(leaf.PaneId, saved, shell);
        }
    }

    private void ShowNotStarted(Guid pane, WorkspacePaneSnapshot saved, bool shell)
    {
        if (!controller.Connected || saved.Session is not { } link || saved.ConnectionProfileId is not null ||
            !panes.TryGetValue(pane, out var view) || view.EndedText is not null) return;
        var session = new SessionInfo(link.SessionId, saved.ProfileId, 0, 0, 0, false, true);
        var offer = EndedPaneRule.NotStarted(shell,
            agent: saved is { ProfileId: "generic", AgentProfileId: not null });
        view.ShowEnded(null, EndedBar(pane, view, session, offer, null));
    }
}
