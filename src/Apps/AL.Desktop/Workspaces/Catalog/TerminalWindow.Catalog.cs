using AL.Workspaces;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private WorkspaceCatalogView catalogView = null!;
    private bool openingWorkspace;

    private WorkspaceCatalogView BuildSessionCatalog() => catalogView = new WorkspaceCatalogView(Workspace.Id,
        ReadLiveSessionsAsync, NewSessionAsync, OpenCatalogEntryAsync, RenameSavedSessionAsync, DeleteSavedSessionAsync,
        new SessionLayoutActions(SaveSessionLayoutAsync, RestoreSessionLayoutAsync, PlanMainRestore, DeleteSavedLayoutAsync),
        new SessionRecoveryActions(RecoveryBlocker, StartSessionTerminalsAsync, RunRecoveryExtraAsync),
        Text, Muted, Accent, ThemeBorder, ThemeBackground);

    private async Task OpenSessionCatalogAsync()
    {
        if (!closing) await tools.OpenAsync("Sessions");
    }

    private async Task OpenSessionLayoutsAsync()
    {
        if (!closing && await tools.OpenAsync("Sessions")) await catalogView.ShowLayoutsAsync(Workspace.Id);
    }

    private async Task<LiveSessions> ReadLiveSessionsAsync()
    {
        var host = await ReadHomeInventoryAsync();
        return new(host, OpenSessionWindows().GroupBy(window => window.Workspace.Id)
            .ToDictionary(group => group.Key, Describe)) { PaneWindows = SessionsInPaneWindows() };

        static OpenSession Describe(IGrouping<Guid, TerminalWindow> windows)
        {
            var layouts = windows.Where(window => !window.restoringMainSnapshot)
                .Select(window => window.CaptureMainWindow()).OfType<WorkspaceWindowSnapshot>().ToArray();
            var ended = windows.SelectMany(window => window.panes)
                .Where(pane => pane.Value.Controller.Current is { Exited: true }).Select(pane => pane.Key).ToHashSet();
            return new(windows.First().Workspace.DisplayName,
                layouts.Length == 0 ? null : layouts.SelectMany(layout => layout.Tabs).ToArray(), ended);
        }
    }

    private HashSet<Guid> SessionsInPaneWindows() =>
        OpenTerminalWindows().OfType<PaneWorkspaceWindow>().Select(window => window.Workspace.Id).ToHashSet();

    private async Task<string> RenameSavedSessionAsync(Guid id, string name)
    {
        // A session that a window holds can be new and not saved yet. Any other one without a record was removed.
        var held = id == Workspace.Id || OpenSessionWindows().Any(window => window.Workspace.Id == id) ||
            OpenTerminalWindows().OfType<IWorkspaceWindow>().Any(window => window.Workspace.Id == id);
        try
        {
            if (!await Task.Run(() =>
            {
                var catalog = WorkspaceStorage.Catalog();
                if (!held) return catalog.Rename(id, name);
                // One step: the first automatic save of the window can write the record meanwhile.
                catalog.SetName(id, name);
                return true;
            }))
                return "This saved session was already removed.";
        }
        catch (Exception failure) when (IsMainSnapshotFailure(failure))
        {
            return $"Could not rename the session. {failure.Message}";
        }
        RenameOpenSession(id, name);
        return "Session renamed.";
    }

    // Null once the layout is saved; otherwise what the page says.
    private async Task<string?> SaveSessionLayoutAsync(Guid id)
    {
        const string closed = "Open this session to save a layout.";
        TerminalWindow? Holder() => id == Workspace.Id && tabs.Views.Count > 0 ? this : FindOpenWorkspace(id);
        if (closing || Holder() is null) return closed;
        var name = await WorkspaceSnapshotDialog.NameAsync(this, initial: DateTime.Now.ToString("g"));
        if (name is null || closing) return "";
        if (Holder() is not { } window) return closed;
        var (saved, message, _) = await window.SaveMainSnapshotAsync(WorkspaceSnapshotKind.Named, name);
        return saved is null ? message : null;
    }

    private async Task<string> RestoreSessionLayoutAsync(WorkspaceRestoreSelection selection)
    {
        var id = selection.Snapshot.Info.WorkspaceId;
        if (id == Workspace.Id) return await RestoreMainLayoutAsync(selection);
        if (OpenSessionWindows().FirstOrDefault(window => window.Workspace.Id == id && !window.restoringMainSnapshot)
            is { } holder)
        {
            holder.FocusWorkspace();
            return await holder.RestoreMainLayoutAsync(selection);
        }
        if (closing || openingWorkspace) return "Another session operation is in progress.";
        openingWorkspace = true;
        try
        {
            var (_, displayName) = await ReadWorkspaceAsync(id);
            var context = new WorkspaceContext(id)
            {
                DisplayName = displayName, SessionMarkerId = selection.Snapshot.Windows[0].MarkerId
            };
            if (selection.PaneId is null)
                return await ResumeWorkspaceAsync(context, selection.Snapshot,
                    await GetResumePlansAsync(selection.Snapshot), () => closing)
                    ? "Layout restored." : "Session closed.";
            await WorkspaceRestoreCoordinator.OpenAsync(context, selection,
                PlanMainRestore(selection.Snapshot, selection.PaneId), () => closing, neighbour: this);
            ShownInFrame.CloseReplacedInFrame();
            return "Pane restored.";
        }
        catch (Exception failure) when (IsMainSnapshotFailure(failure) ||
            failure is TimeoutException or OperationCanceledException)
        {
            return $"Could not open the saved layout. {failure.Message}";
        }
        finally { openingWorkspace = false; }
    }

    private Task NewSessionAsync() => NewSessionAsync(null);

    private Task NewSessionAsync(Guid? project) => CreateSessionAsync(project, null);

    private async Task CreateSessionAsync(Guid? project, string? firstFolder, Func<bool>? stillCurrent = null)
    {
        if (closing || openingWorkspace || !AllowsAction(AL.Commands.CapabilityRegistry.NewSession)) return;
        openingWorkspace = true;
        try
        {
            var accepted = await WorkspaceSnapshotDialog.NameWithMarkerAsync(this, "New session", "Session name", "Create",
                firstFolder is null ? null : Path.GetFileName(firstFolder), null, firstFolder);
            if (closing || accepted is null) return;
            if (stillCurrent?.Invoke() == false) { Refuse(CommandAvailability.Outdated); return; }
            if (firstFolder is not null) LocalFiles.CheckFolder(firstFolder);
            var (name, markerId) = accepted.Value;
            var context = WorkspaceContext.Create();
            context.DisplayName = name;
            context.SessionMarkerId = markerId;
            await Task.Run(() =>
            {
                if (project is Guid projectId) WorkspaceStorage.Projects().Assign(context.Id, projectId, name);
                else WorkspaceStorage.Catalog().Create(context.Id, name);
            });
            if (project.HasValue) await RefreshProjectsAsync();
            if (closing) return;
            var window = new TerminalWindow(diagnostic: false, workspace: context, createDefault: true)
                { FirstScreenFolder = firstFolder };
            window.ShowBeside(this);
            if (tools.Current == "Sessions") await catalogView.RefreshAsync(context.Id);
            ShownInFrame.CloseReplacedInFrame();
        }
        catch (Exception failure) when (IsMainSnapshotFailure(failure))
        {
            if (!closing) Notify($"Could not create session. {failure.Message}", NoticeSeverity.Failure);
        }
        finally { openingWorkspace = false; }
    }

    // A session can have several windows. The one in this frame comes first.
    private TerminalWindow? FindOpenWorkspace(Guid id) =>
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Windows.OfType<TerminalWindow>()
            .Where(candidate => candidate.Workspace.Id == id && !candidate.closing &&
                !candidate.restoringMainSnapshot && candidate.tabs.Views.Count > 0)
            .OrderByDescending(candidate => candidate.frame == frame).FirstOrDefault();

    internal Task<string> OpenCatalogEntryAsync(Guid id) => OpenCatalogEntryAsync(id, static () => false);

    private async Task<string> OpenCatalogEntryAsync(Guid id, Func<bool> canceled)
    {
        if (closing || openingWorkspace) return "Another session operation is in progress.";
        openingWorkspace = true;
        try
        {
            var coordinator = new WorkspaceOpenCoordinator(ReadWorkspaceAsync, FocusExisting,
                snapshot => GetResumePlansAsync(snapshot), ResumeWorkspaceAsync);
            return await coordinator.OpenAsync(id, () => closing || canceled());
        }
        catch (Exception failure) when (IsMainSnapshotFailure(failure) ||
            failure is TimeoutException or OperationCanceledException)
        {
            return $"Could not open session. {failure.Message}";
        }
        finally { openingWorkspace = false; }
    }

    private static Task<(WorkspaceSnapshot? Snapshot, string? DisplayName)> ReadWorkspaceAsync(Guid id) =>
        Task.Run(() =>
        {
            var snapshot = WorkspaceStorage.Open().Latest(id);
            var entry = WorkspaceStorage.Catalog().Find(id);
            return (snapshot, entry is null ? null : SessionSummary.DisplayName(entry));
        });

    private bool FocusExisting(Guid id)
    {
        if (FindOpenWorkspace(id) is not { } window) return false;
        window.FocusWorkspace();
        return true;
    }

    private void FocusWorkspace()
    {
        tools.ReturnToTerminal();
        BringForward();
        ActiveTerminal.Focus();
    }

    private async Task<bool> ResumeWorkspaceAsync(WorkspaceContext context, WorkspaceSnapshot snapshot,
        WorkspaceAttachPlan plans, Func<bool> canceled)
    {
        var opened = await WorkspaceRestoreCoordinator.OpenAsync(context,
            new WorkspaceRestoreSelection(snapshot, null), plans.Panes, canceled, resume: true,
            // The first window of the app opens the way the last session was closed.
            neighbour: this, ownPlace: firstScreenPending);
        // Prefer active copies across windows. The host still decides whether the writer is free.
        var candidates = opened.SelectMany(window => window.panes.Values.Select(pane =>
            (Window: window, Pane: pane, Active: pane == window.ActivePane))).OrderByDescending(item => item.Active).ToArray();
        var claimed = new HashSet<(Guid Host, Guid Session)>();
        foreach (var (window, pane, _) in candidates)
        {
            if (window.closing || !window.panes.Values.Contains(pane) ||
                pane.Controller.Current is not { Exited: false } session) continue;
            if (claimed.Add((pane.Controller.Generation, session.Id)))
                await pane.Controller.ClaimIfFreeAsync();
        }
        if (opened.FirstOrDefault(w => !w.closing) is not { } target) return false;
        foreach (var window in opened.Where(w => !w.closing)) window.Notify("Session restored.", NoticeSeverity.Success);
        if (!canceled()) target.FocusWorkspace();
        return true;
    }
}
