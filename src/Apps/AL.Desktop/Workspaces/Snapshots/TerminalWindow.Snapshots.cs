using System.Data.Common;
using AL.Workspaces;
using Avalonia;
using Avalonia.Controls;

namespace AL.Desktop;

internal sealed partial class TerminalWindow : IWindowSnapshotParticipant
{
    private readonly WindowSnapshotMap snapshotMap = new();
    private readonly WindowSnapshotWriter snapshotWriter;
    WindowSnapshotWriter IWindowSnapshotParticipant.SnapshotWriter => snapshotWriter;
    // Held until the panes are bound. A window that is thrown away keeps it, so it never saves.
    private PhasePermit? restore;

    private void ConfigureMainSnapshots()
    {
        ConfigureFolderTracking();
        // The host reports a profile after the session appears, so a layout saved before that lacks it.
        Services.SessionProfiles.Changed += MarkMainSnapshotDirty;
        Closed += (_, _) => Services.SessionProfiles.Changed -= MarkMainSnapshotDirty;
        snapshotWriter.ConfigureAutosave(
            failure => Notify($"Could not save the layout. {failure.Message}", NoticeSeverity.Failure),
            ReconcileCpuMembershipAsync);
        PropertyChanged += (_, change) =>
        {
            if (change.Property == WindowStateProperty) MarkMainSnapshotDirty();
        };
    }

    private void MarkMainSnapshotDirty()
    {
        UpdateScreenTabLabels();
        if (!closing && !Phases.IsRestoringLayout)
            foreach (var window in OpenSessionWindows()) window.UpdateScreenOverview();
        if (closing || !Phases.MaySaveLayout || !HasSavableLayout) return;
        snapshotWriter.MarkDirty();
    }

    private async Task FlushPendingLayoutAsync()
    {
        folderTimer.Stop();
        // A clean workspace can be the last one used even if another layout was saved later.
        // Keep its complete multi-window snapshot when closing windows in succession.
        var remember = Phases.MaySaveLayout && HasSavableLayout && IsShownInFrame &&
            !OpenSessionWindows().Any(w => w.tabs.Views.Count > 0) &&
            Avalonia.Application.Current?.ApplicationLifetime is
                Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime
                { Args: null or [] or ["--snapshot-probe", _] };
        var dirty = snapshotWriter.StopAutosave();
        try
        {
            await snapshotWriter.FlushAsync(dirty && Phases.MaySaveLayout && HasSavableLayout, remember,
                mayWait: !Phases.SystemShutsDown);
        }
        catch (Exception failure)
        {
            System.Diagnostics.Trace.TraceWarning("Final layout save failed: {0}", failure.Message);
        }
    }

    private async Task SaveMainLayoutAsync()
    {
        if (await WorkspaceSnapshotDialog.NameAsync(this) is { } name)
            await SaveMainSnapshotAsync(WorkspaceSnapshotKind.Named, name);
    }

    internal async Task<(Guid? Id, string Message, NoticeSeverity Severity)> SaveMainSnapshotAsync(WorkspaceSnapshotKind kind, string? name)
    {
        if (closing) return (null, "A layout cannot be saved right now. Try again shortly.", NoticeSeverity.Warning);
        try
        {
            using var saving = kind == WorkspaceSnapshotKind.Named ? statusBar.Activity.Begin("Saving layout…") : null;
            // A session whose last screen was closed saves that fact by itself, but has nothing to keep under a name.
            var id = kind == WorkspaceSnapshotKind.Named && sessionEmptied &&
                OpenSessionWindows().Where(w => w.Workspace.Id == Workspace.Id).All(w => w.tabs.Views.Count == 0)
                    ? null : await snapshotWriter.SaveAsync(kind, name);
            if (id is null)
            {
                if (kind == WorkspaceSnapshotKind.Named) Notify("Open a session before saving a layout.", NoticeSeverity.Warning);
                return (null, "Open a session before saving a layout.", NoticeSeverity.Warning);
            }
            if (!closing && kind == WorkspaceSnapshotKind.Named) Notify($"Saved layout “{name}”.", NoticeSeverity.Success);
            return (id, kind == WorkspaceSnapshotKind.Named ? $"Saved layout “{name}”." : "Layout saved.",
                NoticeSeverity.Success);
        }
        catch (Exception failure) when (IsMainSnapshotFailure(failure))
        {
            if (!closing) Notify($"Could not save the layout. {failure.Message}", NoticeSeverity.Failure);
            return (null, $"Could not save the layout. {failure.Message}", NoticeSeverity.Failure);
        }
    }

    private WorkspaceWindowSnapshot? CaptureForSave()
    {
        // A dropped connection is not an authoritative empty inventory. Keep the
        // previous multi-window snapshot intact until all live profiles are known.
        if (!((IWorkspaceWindow)this).CanCapture)
            throw new InvalidOperationException("Reconnect the session host before saving this layout.");
        return CaptureMainWindow();
    }

    // A window keeps its layout on disk while it has screens, and also once the person closed the last one.
    private bool HasSavableLayout => tabs.Views.Count > 0 || sessionEmptied;

    internal WorkspaceWindowSnapshot? CaptureMainWindow()
    {
        if (tabs.Views.Count > 0) sessionEmptied = false;
        var saved = snapshotMap.Capture(tabs, layouts, screenNames, screens.Root, displayedTab, WindowState, themeSelection.Own?.Name,
            CaptureMainPane, Workspace.SessionMarkerId, sessionEmptied);
        return saved is null ? null : saved with { Dock = CaptureDock() };
    }

    private PaneSnapshotBinding CaptureMainPane(WorkspacePane pane)
    {
        var source = panes.GetValueOrDefault(pane.PaneId);
        var attached = source?.Controller.Current;
        var session = attached ?? controller.Sessions.FirstOrDefault(item => item.Id == pane.SessionId);
        var saved = restoredPaneBindings.GetValueOrDefault(pane.PaneId);
        var profile = session?.Shell ?? saved?.ProfileId ?? "generic";
        var generation = session is { Exited: false } && session.Id == pane.SessionId
            ? attached is null ? controller.Generation : source!.Controller.Generation : Guid.Empty;
        var font = source?.FontSizeOverride;
        if (source is null && fontSizes.TryGetValue(pane.PaneId, out var savedFont)) font = savedFont;
        var ssh = session is { } live ? sshProfiles.GetValueOrDefault(live.Id) : null;
        var connectionId = ssh?.Id ?? saved?.ConnectionProfileId;
        var destination = ssh is null || saved?.ConnectionProfileId == ssh.Id && saved.ConnectionDestination is not null
            ? saved?.ConnectionDestination : SshDestinationSummary(ssh);
        return new PaneSnapshotBinding(WindowRestorePlanner.NormalizeProfile(profile), saved?.WorkingDirectoryId,
            font, generation == Guid.Empty ? null : generation, saved?.Session, paneNames.GetValueOrDefault(pane.PaneId),
            connectionId, destination,
            connectionId is null ? PaneAgentProfile.For(pane.SessionId, Services.SessionProfiles, saved) : null);
    }

    internal static string SshDestinationSummary(ConnectionProfile profile)
    {
        var host = profile.Host.Contains(':') && !(profile.Host.StartsWith('[') && profile.Host.EndsWith(']'))
            ? $"[{profile.Host}]" : profile.Host;
        return $"{(profile.User is null ? "" : profile.User + "@")}{host}{(profile.Port is null ? "" : ":" + profile.Port.Value.ToString(System.Globalization.CultureInfo.InvariantCulture))}";
    }

    private IReadOnlyList<WorkspacePaneRestore> PlanMainRestore(WorkspaceSnapshot snapshot, Guid? paneId) =>
        WindowRestorePlanner.Plan(snapshot, paneId, controller);

    private async Task<string> RestoreMainLayoutAsync(WorkspaceRestoreSelection selection)
    {
        try
        {
            if (closing) return "The session is closing.";
            if (selection.Snapshot.Info.WorkspaceId != Workspace.Id) return "This layout belongs to another session.";
            using var restoring = statusBar.Activity.Begin("Restoring layout…");
            var plans = PlanMainRestore(selection.Snapshot, selection.PaneId);
            await WorkspaceRestoreCoordinator.OpenAsync(Workspace, selection, plans, () => closing);
            return selection.PaneId is null ? "Layout restored." : "Pane restored.";
        }
        catch (Exception failure) when (IsMainSnapshotFailure(failure))
        {
            var message = $"Could not open the saved layout. {failure.Message}";
            if (!closing) Notify(message, NoticeSeverity.Failure);
            return message;
        }
    }

    internal static Task<WorkspaceAttachPlan> GetResumePlansAsync(WorkspaceSnapshot snapshot,
        CancellationToken token = default) => WindowRestorePlanner.ResumeAsync(snapshot, token);

    internal static async Task<TerminalWindow> OpenRestoredMainWindowAsync(WorkspaceWindowSnapshot saved,
        IReadOnlyList<WorkspacePaneRestore> plans, WorkspaceContext workspace, bool resume = false)
    {
        var prepared = await PrepareRestoredWindowAsync(saved, plans, workspace, resume);
        try
        {
            await prepared.Attach();
            prepared.Window.CompleteWorkspaceResume();
        }
        catch
        {
            await prepared.Window.CloseForRestoreRollbackAsync();
            throw;
        }
        await RestoreControlAsync([prepared.Window], resume);
        return prepared.Window;
    }

    internal sealed record PreparedWindow(TerminalWindow Window, Func<Task> Attach);

    internal static async Task<PreparedWindow> PrepareRestoredWindowAsync(WorkspaceWindowSnapshot saved,
        IReadOnlyList<WorkspacePaneRestore> plans, WorkspaceContext workspace, bool resume,
        TerminalWindow? neighbour = null, bool ownPlace = false, AppServices? services = null)
    {
        var restored = new TerminalWindow(diagnostic: true, workspace: workspace, services: services);
        restored.Phases.TryEnter(WindowPhase.RestoringLayout, out restored.restore, out _);
        try
        {
            if (resume)
            {
                if (saved.Id == Guid.Empty) throw new InvalidDataException("Invalid saved window ID.");
                restored.snapshotMap.WindowId = saved.Id;
            }
            return await restored.ShowRestoredMainWindowAsync(saved, plans, resume, neighbour, ownPlace);
        }
        catch
        {
            await restored.CloseForRestoreRollbackAsync();
            throw;
        }
    }

    private async Task<PreparedWindow> ShowRestoredMainWindowAsync(WorkspaceWindowSnapshot saved, IReadOnlyList<WorkspacePaneRestore> plans,
        bool resume, TerminalWindow? neighbour, bool ownPlace)
    {
        CommitTheme(saved.ThemeId is { } own ? TerminalTheme.All.Single(theme => theme.Name == own) : null);
        var pending = new List<PendingRestoredScreen>();
        var ids = new Dictionary<Guid, Guid>();
        sessionEmptied = saved.Tabs.Length == 0;
        ShowsHomeWithoutScreen = true;
        foreach (var tab in saved.Tabs)
        {
            var screen = await CreateRestoredScreenAsync(tab, plans, preserveIds: resume);
            try { InstallRestoredScreen(screen); }
            catch
            {
                await WindowRestoreAdapter.DisposeAsync(screen);
                throw;
            }
            pending.Add(screen);
            ids.Add(tab.Id, screen.ViewId);
            if (tab.Id == saved.ActiveTabId) navigation.RestoredScreen = screen.ViewId;
        }

        if (saved.Tabs.Length > 0) screens.SetLayout(ScreenLayoutState.Map(saved.VisibleScreens(), id => ids[id]));
        WindowState = saved.Mode switch
        {
            WorkspaceWindowMode.Maximized => WindowState.Maximized,
            WorkspaceWindowMode.FullScreen => WindowState.FullScreen,
            _ => WindowState.Normal
        };
        navigation.Invalidate();
        Refresh();
        if (saved.Dock is { } dock) RestoreDock(dock);
        ShowBeside(neighbour, ownPlace);
        using var joining = statusBar.Activity.Begin("Connecting to host…");
        await controller.StartAsync();
        if (!controller.Connected)
            throw new InvalidOperationException($"The session host did not accept the window. {controller.Message}");
        return new PreparedWindow(this, async () =>
        {
            var count = 0;
            using var activity = statusBar.Activity.Begin("Restoring panes…", pending.Sum(screen => screen.Panes.Count));
            foreach (var screen in pending)
                await AttachRestoredScreenAsync(screen, allowPlaceholder: resume, resolved: () => activity.Report(++count));
        });
    }

    internal static async Task RestoreControlAsync(IReadOnlyList<TerminalWindow> windows, bool resume)
    {
        var checking = windows.Where(w => !w.closing && w.panes.Count > 0)
            .Select(w => w.statusBar.Activity.Begin("Checking control…")).ToArray();
        try
        {
            await RestoredControl.ClaimAsync(windows.Where(w => !w.closing).SelectMany(w =>
                w.panes.Values.Select(pane => (pane.Controller, pane == w.ActivePane))));
        }
        finally
        {
            foreach (var activity in checking) activity.Dispose();
        }
        foreach (var window in windows.Where(w => !w.closing))
        {
            var outcome = RestoreOutcome.Inspect(window.panes.Values.Select(pane => pane.Controller));
            window.Notify(outcome.Describe(resume), outcome.Severity);
        }
    }

    internal void CompleteWorkspaceResume()
    {
        restore?.Dispose();
        // The screens now follow the terminals that ended during the restore.
        Refresh();
        RefreshSessionTabs();
        if (!closing) ActiveTerminal.Focus();
    }

    private const int ScreenLimit = 24;

    private Task<PendingRestoredScreen> CreateRestoredScreenAsync(WorkspaceTabSnapshot tab,
        IReadOnlyList<WorkspacePaneRestore> plans, bool preserveIds) =>
        WindowRestoreAdapter.CreateAsync(tab, plans, preserveIds,
            (leaf, generation) => new Pane(leaf, ActivateWorkspacePane, committedTheme, InputScopes,
                PaneAgents.Of(Services))
                { ExpectedGeneration = generation },
            (tabId, leaf, pane, state) =>
            {
                if (pane.Binding.FontSizeDip is int savedSize)
                    pane.View.SetFontSize(savedSize, isOverride: true);
                ConfigurePaneMenu(leaf, pane.View);
                if (state != WorkspaceRestoreStatus.AttachAvailable)
                    AddRecoveryActions(tabId, leaf.PaneId, pane.View, pane.Binding);
            });

    private void CheckScreenInstallation(PendingRestoredScreen screen)
    {
        if (closing) throw new InvalidOperationException("The destination window is closing.");
        if (tabs.Views.Count >= ScreenLimit) throw new InvalidDataException("The destination has reached its screen limit.");
        if (screen.SavedId is Guid saved)
        {
            var existing = layouts.Values.SelectMany(layout => NodeIds(layout.Root))
                .Concat(snapshotMap.SavedIds(tabs))
                .Append(snapshotMap.WindowId).ToHashSet();
            if (!existing.Add(saved) || NodeIds(screen.Layout.Root).Any(id => !existing.Add(id)))
                throw new InvalidDataException("The destination already has one of these session IDs.");
        }
        if (screen.Panes.Keys.Any(id => panes.ContainsKey(id) || restoredPaneBindings.ContainsKey(id)))
            throw new InvalidDataException("The destination already has one of these panes.");
    }

    private void InstallRestoredScreen(PendingRestoredScreen screen)
    {
        CheckScreenInstallation(screen);
        layouts.Add(screen.ViewId, screen.Layout);
        tabs.AddRestoredView(screen.ViewId);
        if (screen.DisplayName is { } name) screenNames[screen.ViewId] = name;
        if (screen.SavedId is Guid id) snapshotMap.Add(screen.ViewId, id);
        snapshotMap.SetMarkerId(screen.ViewId, screen.MarkerId);
        foreach (var (paneId, pending) in screen.Panes)
        {
            restoredPaneBindings.Add(paneId, pending.Binding);
            if (pending.Binding.DisplayName is { } label) paneNames[paneId] = label;
            else paneNames.Remove(paneId);
            panes.Add(paneId, pending.View);
            pending.View.Controller.Changed += RefreshActivePane;
        }
    }

    private static IEnumerable<Guid> NodeIds(WorkspaceNode node) => node is WorkspaceSplit branch
        ? NodeIds(branch.First).Concat(NodeIds(branch.Second)).Prepend(branch.Id) : [node.Id];

    private async Task AttachRestoredScreenAsync(PendingRestoredScreen screen, bool allowPlaceholder = false,
        Action? resolved = null)
    {
        await WindowRestoreAdapter.AttachAsync(screen, () => closing, allowPlaceholder ? RecoverUnavailablePaneAsync : null,
            resolved);
        var catalog = connectionProfiles;
        if (screen.Panes.Values.Any(pending => pending.Binding.ConnectionProfileId is not null) && catalog.Length == 0)
        {
            try { catalog = await Task.Run(() => ConnectionProfileStore.Open().List().ToArray()); }
            catch (Exception failure) when (IsConnectionCatalogFailure(failure))
            { System.Diagnostics.Trace.TraceWarning("Could not load SSH profile mappings during restore: {0}", failure.Message); }
        }
        foreach (var (paneId, pending) in screen.Panes)
        {
            if (pending.Binding.ConnectionProfileId is not Guid profileId || pending.Binding.Session is not { } link ||
                pending.View.Controller.Current is not { Exited: false } live || live.Id != link.SessionId ||
                pending.View.Controller.Generation != link.OwnerGeneration) continue;
            var profile = catalog.FirstOrDefault(item => item.Id == profileId);
            if (profile is { Protocol: ConnectionProtocol.Ssh }) sshProfiles[live.Id] = profile;
        }
    }

    private bool TrySelectRestoredTab(Guid? viewId)
    {
        if (tabs.FindView(viewId) is not { IsRestored: true } tab) return false;
        if (navigation.RestoredScreen != tab.ViewId) navigation.ViewChanged();
        navigation.RestoredScreen = tab.ViewId;
        search.Dismiss(false);
        navigation.Invalidate();
        Refresh();
        ActiveTerminal.Focus();
        MarkMainSnapshotDirty();
        return true;
    }

    private async Task<bool> TryCloseRestoredTabAsync(Guid viewId)
    {
        if (tabs.FindView(viewId) is not { IsRestored: true }) return false;
        var wasActive = navigation.RestoredScreen == viewId;
        var next = tabs.RemoveView(viewId);
        if (wasActive)
        {
            navigation.RestoredScreen = null;
            navigation.ViewChanged();
        }
        await DisposeTabPanesAsync(viewId);
        if (wasActive && next is not null) await SelectViewAsync(next.ViewId);
        navigation.Invalidate();
        Refresh();
        MarkMainSnapshotDirty();
        return true;
    }

    private static bool IsMainSnapshotFailure(Exception failure) =>
        failure is DbException or IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException;
}
