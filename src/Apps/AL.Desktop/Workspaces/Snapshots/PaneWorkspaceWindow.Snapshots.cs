using AL.Workspaces;
using Avalonia.Controls;
using Avalonia.Threading;

namespace AL.Desktop;

internal sealed partial class PaneWorkspaceWindow
{
    private static readonly HashSet<string> themes = new(TerminalTheme.All.Select(t => t.Name), StringComparer.Ordinal);
    private readonly Dictionary<Guid, WorkspacePaneSnapshot> savedPanes = new();
    private readonly Dictionary<Guid, WorkspaceRestoreStatus> restoredStates = new();
    private readonly DispatcherTimer snapshotTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private Guid snapshotWindowId = Guid.NewGuid();
    private Guid snapshotTabId = Guid.NewGuid();
    private string? snapshotTabMarkerId;
    private (WorkspaceSnapshot Snapshot, Guid? PaneId)? restoreSelection;
    private bool snapshotsReady;
    private bool snapshotDirty;

    private async Task OpenSavedAsync()
    {
        var selection = await WorkspaceSnapshotDialog.ChooseAsync(this, WorkspaceStorage.Open(), Workspace.Id);
        if (!closing && selection?.Snapshot.Info.WorkspaceId == Workspace.Id)
            await OpenSelectionAsync(selection);
    }

    internal Task<IReadOnlyList<TerminalWindow>> OpenSelectionAsync(WorkspaceRestoreSelection selection)
    {
        if (selection.Snapshot.Info.WorkspaceId != Workspace.Id)
            throw new InvalidOperationException("This layout belongs to another session.");
        var plans = PlanRestore(selection.Snapshot, selection.PaneId);
        return WorkspaceRestoreCoordinator.OpenAsync(Workspace, selection, plans, () => closing);

    }

    private static WorkspaceWindowSnapshot FindWindow(WorkspaceSnapshot snapshot, Guid? paneId) => paneId is { } pane
        ? snapshot.Windows.Single(window => window.Tabs.Any(t => t.Root.EnumeratePanes().Any(p => p.Id == pane)))
        : snapshot.Windows.Single();

    internal static PaneWorkspaceWindow OpenRestored(WorkspaceSnapshot snapshot, Guid? paneId = null)
    {
        var savedWindow = FindWindow(snapshot, paneId);
        if (savedWindow.Tabs.Length == 0)
            throw new InvalidDataException("The saved session has no screens.");
        if (paneId is null && savedWindow.Tabs.Length != 1)
            throw new InvalidDataException("This window can restore one pane layout at a time.");
        var savedTheme = savedWindow.ThemeId is not { } name ? null
            : TerminalTheme.All.SingleOrDefault(t => t.Name == name)
                ?? throw new InvalidDataException("The saved theme is unavailable.");
        var window = new PaneWorkspaceWindow(null, savedTheme, workspace: new WorkspaceContext(snapshot.Info.WorkspaceId)) { restoreSelection = (snapshot, paneId) };
        window.Show();
        return window;
    }

    private void ConfigureSnapshots()
    {
        // The host reports a profile after the session appears, so a layout saved before that lacks it.
        AgentSessionProfiles.Shared.Changed += MarkSnapshotDirty;
        Closed += (_, _) => AgentSessionProfiles.Shared.Changed -= MarkSnapshotDirty;
        AddButton("Save layout", WorkspaceIcon.Save, SaveNamedAsync);
        AddButton("Open saved layout", WorkspaceIcon.LayoutRestore, OpenSavedAsync);
        AddButton("Start saved profile", WorkspaceIcon.Terminal, StartSavedProfileAsync);
        AddButton("New conversation", WorkspaceIcon.Plus, StartNewConversationAsync);
        snapshotTimer.Tick += async (_, _) =>
        {
            snapshotTimer.Stop();
            if (operating || Workspace.IsChangingLayout(this) || !Workspace.CanCapture(this))
            {
                if (!closing) snapshotTimer.Start();
                return;
            }
            await RunAsync(SaveAutomaticAsync);
        };
        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty) MarkSnapshotDirty();
        };
    }

    private async Task OpenWorkspaceAsync()
    {
        await directory.StartAsync();
        if (restoreSelection is { } selection)
        {
            RestoreLayout(selection.Snapshot, selection.PaneId);
            Notify("Layout restored. Take control of a running terminal or start a saved profile in an empty pane.",
                NoticeSeverity.Success);
        }
        else if (directory.Connected)
            Notify("Select a terminal to split, or create a shell.", NoticeSeverity.Information);
        else
            Notify(directory.Message, NoticeSeverity.Failure);
        RefreshLayout();
        foreach (var pane in panes.Values.ToArray())
        {
            await pane.ConnectAsync();
            if (layout.Panes.SingleOrDefault(leaf => leaf.PaneId == pane.PaneId)?.SessionId is Guid session)
                await ShowEarlyEndAsync(pane.PaneId, session, pane.ExpectedGeneration ?? directory.Generation);
        }
        snapshotsReady = true;
        if (restoreSelection is null) MarkSnapshotDirty();
    }

    private IReadOnlyList<WorkspacePaneRestore> PlanRestore(WorkspaceSnapshot snapshot, Guid? paneId)
    {
        var owner = directory.Connected
            ? new WorkspaceOwnerInventory(directory.Generation,
                directory.Sessions.Where(s => !s.Exited).Select(s => s.Id).ToHashSet(), new HashSet<Guid>())
            : null;
        return WorkspaceRestorePlanner.Plan(snapshot, WindowRestorePlanner.SnapshotProfiles, themes, owner, paneId);
    }

    private void RestoreLayout(WorkspaceSnapshot snapshot, Guid? paneId)
    {
        var plans = PlanRestore(snapshot, paneId);
        var savedWindow = FindWindow(snapshot, paneId);
        var tab = paneId is { } only
            ? savedWindow.Tabs.Single(t => t.Root.EnumeratePanes().Any(p => p.Id == only))
            : savedWindow.Tabs.Single();
        if (paneId is { } one)
            tab = tab with { ActivePaneId = one, Root = tab.Root.EnumeratePanes().Single(p => p.Id == one) };
        else
        {
            snapshotWindowId = savedWindow.Id;
            snapshotTabId = tab.Id;
            snapshotTabMarkerId = tab.MarkerId;
            Workspace.SessionMarkerId = savedWindow.MarkerId;
            WindowState = savedWindow.Mode switch
            {
                WorkspaceWindowMode.Maximized => WindowState.Maximized,
                WorkspaceWindowMode.FullScreen => WindowState.FullScreen,
                _ => WindowState.Normal
            };
        }
        foreach (var pane in tab.Root.EnumeratePanes()) savedPanes[pane.Id] = pane;
        foreach (var plan in plans) restoredStates[plan.PaneId] = plan.Status;
        layout = PaneWorkspaceSnapshotMapper.Restore(tab, plans);
    }

    private void MarkSnapshotDirty()
    {
        if (!snapshotsReady || closing) return;
        snapshotDirty = true;
        snapshotTimer.Stop();
        snapshotTimer.Start();
    }

    private async Task SaveNamedAsync()
    {
        var name = await WorkspaceSnapshotDialog.NameAsync(this);
        if (name is null) return;
        var snapshot = CaptureSnapshot(WorkspaceSnapshotKind.Named, name);
        await Workspace.SaveAsync(snapshot);
        Notify($"Saved layout “{name}”.", NoticeSeverity.Success);
    }

    private async Task SaveAutomaticAsync()
    {
        if (!snapshotDirty) return;
        snapshotDirty = false;
        try
        {
            var snapshot = CaptureSnapshot(WorkspaceSnapshotKind.Automatic, null);
            await Workspace.SaveAsync(snapshot);
        }
        catch
        {
            snapshotDirty = true;
            throw;
        }
    }

    private async Task SaveLastAsync(bool mayWait)
    {
        if (!snapshotDirty) return;
        using var held = PendingFinalSaves.Hold(this);
        var atClose = Workspace.Members(this);
        if (mayWait) await LayoutSettle.WaitAsync(() => Workspace.IsChangingLayout(this));
        if (Workspace.CaptureLast(this, atClose, out _) is { } snapshot) await Workspace.SaveAsync(snapshot);
        snapshotDirty = false;
    }

    private WorkspaceSnapshot CaptureSnapshot(WorkspaceSnapshotKind kind, string? name) =>
        Workspace.Capture(this, kind, name) ?? throw new InvalidOperationException("No session to save.");

    WorkspaceWindowSnapshot IWorkspaceWindow.CaptureWindow()
    {
        var mode = WindowState switch
        {
            WindowState.Maximized => WorkspaceWindowMode.Maximized,
            WindowState.FullScreen => WorkspaceWindowMode.FullScreen,
            _ => WorkspaceWindowMode.Normal
        };
        // Its last pane was closed, so the session keeps no screen for this window.
        if (emptied)
            return new WorkspaceWindowSnapshot(snapshotWindowId, mode, theme.Name, Guid.Empty, [], null,
                Workspace.SessionMarkerId);
        var tab = PaneWorkspaceSnapshotMapper.CaptureTab(snapshotTabId, layout, pane =>
        {
            var control = panes[pane.PaneId];
            var live = control.Controller.Current;
            var shell = live?.Shell ?? directory.Sessions.FirstOrDefault(s => s.Id == pane.SessionId)?.Shell ??
                savedPanes.GetValueOrDefault(pane.PaneId)?.ProfileId ?? "cmd";
            var generation = live is { Exited: false } && live.Id == pane.SessionId &&
                control.Controller.Generation != Guid.Empty ? control.Controller.Generation : (Guid?)null;
            var saved = savedPanes.GetValueOrDefault(pane.PaneId);
            // The name and the connection belong to the saved terminal. Another one does not inherit them.
            var own = saved is not null && (pane.SessionId is null || saved.Session?.SessionId == pane.SessionId)
                ? saved : null;
            return new PaneSnapshotBinding(WindowRestorePlanner.NormalizeProfile(shell), null, control.FontSizeOverride, generation,
                saved?.Session, own?.DisplayName, own?.ConnectionProfileId, own?.ConnectionDestination,
                PaneAgentProfile.For(pane.SessionId, AgentSessionProfiles.Shared, saved));
        }) with { MarkerId = snapshotTabMarkerId };
        return new WorkspaceWindowSnapshot(snapshotWindowId, mode, themeSelection.Own?.Name, tab.Id, [tab], MarkerId: Workspace.SessionMarkerId);
    }

    private async Task StartSavedProfileAsync()
    {
        var target = layout.Panes.Single(p => p.PaneId == layout.ActivePaneId);
        if (target.SessionId is not null || !savedPanes.TryGetValue(target.PaneId, out var saved))
        {
            Notify("Select an empty restored pane first.", NoticeSeverity.Warning);
            return;
        }
        var shell = saved.ProfileId;
        if (shell == "generic" && saved.AgentProfileId is not null)
        {
            await StartSavedAgentAsync(target, saved, saved.AgentProfileId.Value);
            return;
        }
        if (shell == "generic")
        {
            Notify("Open CLI discovery in the main window to review and start a command.", NoticeSeverity.Warning);
            return;
        }
        if (!directory.Connected)
        {
            Notify("Connect to the session host first.", NoticeSeverity.Warning);
            return;
        }
        if (!ShellSelection.CanStart(shell, directory.Shells))
        {
            Notify(ShellSelection.Missing(shell), NoticeSeverity.Warning);
            return;
        }
        if (saved.AgentProfileId is not null && ShellSelection.AccountRefusal(shell) is { } unsupported)
        {
            Notify(unsupported, NoticeSeverity.Warning);
            return;
        }
        if (saved.AgentProfileId is { } account)
        {
            // A shell of this pane never opens without its account.
            if (await SavedProfileLauncher.AccountRefusalAsync(account) is { } refusal)
            {
                Notify(refusal, NoticeSeverity.Warning);
                return;
            }
        }
        var created = await Shells.StartAsync(directory, new(shell, Domain: domain, Account: saved.AgentProfileId),
            (80, 24), stillWanted: () => !closing && savedPanes.GetValueOrDefault(target.PaneId) == saved);
        if (created is null)
        {
            Notify(directory.Message, NoticeSeverity.Warning);
            return;
        }
        if (saved.AgentProfileId is { } owner) AgentSessionProfiles.Shared.Remember(created.Id, owner);
        await directory.DetachAsync();
        if (await ShowInPaneAsync(target.PaneId, created.Id) is null && !closing)
            throw new InvalidOperationException("The selected pane changed. The shell remains available in the terminal list.");
    }

    /// <summary>Shows the session in the empty restored pane. Null when the pane or the window is gone.</summary>
    private async Task<WorkspacePaneView?> ShowInPaneAsync(Guid paneId, Guid session)
    {
        if (closing || !panes.TryGetValue(paneId, out var previous) || !layout.TryBind(paneId, session, out var next))
            return null;
        panes.Remove(paneId);
        restoredStates.Remove(paneId);
        layout = next;
        RefreshLayout();
        await previous.DisposeAsync();
        if (closing || !panes.TryGetValue(paneId, out var pane)) return null;
        await pane.ConnectAsync();
        Activate(paneId);
        pane.FocusTerminal();
        MarkSnapshotDirty();
        // The pane then says how its terminal ended.
        await ShowEarlyEndAsync(paneId, session, directory.Generation);
        return pane;
    }
}
