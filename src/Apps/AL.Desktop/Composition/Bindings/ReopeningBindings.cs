using AL.Session.Contracts;
using AL.Workspaces;

namespace AL.Desktop;

internal sealed class ReopeningBindings(TerminalWindow ui)
{
    private readonly ClosedScreens closedScreens = new();

    internal string? ReopenBlocker => closedScreens.Count == 0 ? "No screen was closed in this window."
        : ui.Toolbar.tabs.Views.Count >= TerminalWindow.ScreenLimit ? $"This window has {TerminalWindow.ScreenLimit} screens. Close one first." : null;

    // Taken before a close, while the terminals of the screen still run.
    internal WorkspaceTabSnapshot? CaptureScreen(Guid screen)
    {
        var window = ui.Saving.CaptureMainWindow();
        return ui.Saving.snapshotMap.SavedId(screen) is Guid saved ? window?.Tabs.FirstOrDefault(tab => tab.Id == saved) : null;
    }

    internal void RememberClosed(Guid screen, WorkspaceTabSnapshot? captured)
    {
        if (captured is not null && ui.Toolbar.tabs.FindView(screen) is null) closedScreens.Add(captured);
    }

    internal async Task ReopenClosedScreenAsync()
    {
        if (ReopenBlocker is not null || ui.closing || ui.ClosingScreens.closingPanes || ui.Phases.IsChangingLayout || ui.controller.Busy) return;
        using var importing = ui.Phases.Enter(WindowPhase.ImportingScreen, ui.PaneUi.Refuse);
        if (importing is null || closedScreens.Take() is not { } saved) return;
        using var reopening = ui.statusBar.Activity.Begin("Reopening screen…");
        PendingRestoredScreen? staged = null;
        var installed = false;
        try
        {
            ui.tools.ReturnToTerminal();
            if (ui.controller.Connected) await ui.controller.RefreshListAsync();
            var info = new WorkspaceSnapshotInfo(Guid.NewGuid(), ui.Workspace.Id, DateTimeOffset.UtcNow, null,
                WorkspaceSnapshotKind.Automatic, WorkspaceSnapshot.CurrentSchemaVersion);
            var window = new WorkspaceWindowSnapshot(Guid.NewGuid(), WorkspaceWindowMode.Normal, null, saved.Id, [saved]);
            var plans = ui.Saving.PlanMainRestore(new WorkspaceSnapshot(info, [window]), null);
            staged = await ui.Saving.CreateRestoredScreenAsync(saved, plans, preserveIds: false);
            if (ui.closing) return;
            ui.Saving.InstallRestoredScreen(staged);
            installed = true;
            await ui.ScreenUi.SelectViewAsync(staged.ViewId);
            await ui.Saving.AttachRestoredScreenAsync(staged, allowPlaceholder: true);
            if (!ui.closing)
                await RestoredControl.ClaimAsync(staged.Panes.Keys.Select(id => ui.PaneUi.panes.GetValueOrDefault(id))
                    .OfType<Pane>().Select(view => (view.Controller, view == ui.PaneUi.ActivePane)));
        }
        catch (Exception failure) when (TerminalWindow.IsMainSnapshotFailure(failure) ||
            failure is TimeoutException or OperationCanceledException)
        {
            if (!ui.closing) ui.Notify($"Could not reopen the screen. {failure.Message}", NoticeSeverity.Failure);
        }
        finally
        {
            importing.Dispose();
            if (!ui.closing) ui.Refresh();
            if (!installed)
            {
                closedScreens.Add(saved);
                if (staged is not null) await WindowRestoreAdapter.DisposeAsync(staged);
            }
        }
        if (!installed || ui.closing) return;
        ui.Saving.MarkMainSnapshotDirty();
        await StartClosedPanesAsync(staged!.ViewId);
    }

    private async Task StartClosedPanesAsync(Guid screen)
    {
        if (!ui.PaneUi.layouts.TryGetValue(screen, out var layout)) return;
        var folder = (await ui.SessionsUi.ReadRecoveryProfileAsync())?.Folder ?? "";
        foreach (var leaf in layout.Panes.Where(leaf => leaf.SessionId is null).ToArray())
        {
            if (ui.closing || !ui.PaneUi.restoredPaneBindings.TryGetValue(leaf.PaneId, out var saved)) continue;
            // Only a shell starts by itself: no agent, no connection and no tool.
            var shell = saved.ConnectionProfileId is null && saved.ProfileId != "generic";
            if (shell && ui.controller.Connected &&
                await ui.SessionsUi.StartRestoredMainProfileAsync(screen, leaf.PaneId, folder: folder) is not null) continue;
            ShowNotStarted(leaf.PaneId, saved, shell);
        }
    }

    private void ShowNotStarted(Guid pane, WorkspacePaneSnapshot saved, bool shell)
    {
        if (!ui.controller.Connected || saved.Session is not { } link || saved.ConnectionProfileId is not null ||
            !ui.PaneUi.panes.TryGetValue(pane, out var view) || view.EndedText is not null) return;
        var session = new SessionInfo(link.SessionId, saved.ProfileId, 0, 0, 0, false, true);
        var offer = EndedPaneRule.NotStarted(shell,
            agent: saved is { ProfileId: "generic", AgentProfileId: not null });
        view.ShowEnded(null, ui.Explorer.EndedBar(pane, view, session, offer, null));
    }
}
