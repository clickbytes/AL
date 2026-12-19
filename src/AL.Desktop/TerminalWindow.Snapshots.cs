using System.Data.Common;
using AL.Session.Client;
using AL.Workspaces;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private static readonly HashSet<string> SnapshotProfiles = new(StringComparer.Ordinal)
        { "cmd", "powershell", "pwsh", "generic" };
    private static readonly HashSet<string> SnapshotThemes = new(TerminalTheme.All.Select(theme => theme.Name), StringComparer.Ordinal);
    private readonly Dictionary<Guid, WorkspacePaneSnapshot> restoredPaneBindings = [];
    private readonly Dictionary<Guid, Guid> snapshotTabIds = [];
    private Guid mainSnapshotWindow = Guid.NewGuid();
    private readonly DispatcherTimer mainSnapshotTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private Guid? restoredTabSelection;
    private int savingMainSnapshots;
    private Task pendingSnapshotWrite = Task.CompletedTask;
    private bool restoringMainSnapshot;
    private LayoutsView layoutsView = null!;

    private Control BuildLayoutsView() => layoutsView = new LayoutsView(Workspace.Id, Surface, ThemeBackground, Text, Muted,
        Accent, ThemeBorder, SaveMainSnapshotAsync, RestoreMainLayoutAsync, PlanMainRestore);

    private void RefreshLayoutsView() => layoutsView.Refresh();

    private void ConfigureMainSnapshots()
    {
        ConfigureFolderTracking();
        mainSnapshotTimer.Tick += async (_, _) =>
        {
            mainSnapshotTimer.Stop();
            if (closing || restoringMainSnapshot) return;
            if (savingMainSnapshots > 0)
            {
                mainSnapshotTimer.Start();
                return;
            }
            await SaveMainSnapshotAsync(WorkspaceSnapshotKind.Automatic, null);
        };
        PropertyChanged += (_, change) =>
        {
            if (change.Property == WindowStateProperty) MarkMainSnapshotDirty();
        };
    }

    private void MarkMainSnapshotDirty()
    {
        UpdateScreenTabLabels();
        if (!closing && !restoringMainSnapshot)
            foreach (var window in OpenSessionWindows()) window.UpdateScreenOverview();
        if (closing || restoringMainSnapshot || tabs.Views.Count == 0) return;
        mainSnapshotTimer.Stop();
        mainSnapshotTimer.Start();
    }

    private async Task FlushPendingLayoutAsync()
    {
        folderTimer.Stop();
        var folders = QueueFolderWrite();
        var dirty = mainSnapshotTimer.IsEnabled;
        mainSnapshotTimer.Stop();
        try
        {
            // Capture synchronously before pane teardown. The workspace queue orders this
            // write after a save already in flight, even when the last window closes.
            if (dirty && !restoringMainSnapshot && !importingScreen && !splitting && tabs.Views.Count > 0 &&
                Workspace.Capture(this, WorkspaceSnapshotKind.Automatic, null) is { } snapshot)
                await Workspace.SaveAsync(snapshot);
            else
                await pendingSnapshotWrite;
        }
        catch (Exception failure)
        {
            System.Diagnostics.Trace.TraceWarning("Final layout save failed: {0}", failure.Message);
        }
        await folders;
    }

    private async Task SaveMainLayoutAsync()
    {
        if (await WorkspaceSnapshotDialog.NameAsync(this) is { } name)
            await SaveMainSnapshotAsync(WorkspaceSnapshotKind.Named, name);
    }

    internal async Task<(Guid? Id, string Message)> SaveMainSnapshotAsync(WorkspaceSnapshotKind kind, string? name)
    {
        if (closing) return (null, "A layout cannot be saved right now. Try again shortly.");
        // The per-workspace FIFO orders explicit saves behind an in-flight autosave.
        savingMainSnapshots++;
        try
        {
            var snapshot = Workspace.Capture(this, kind, name);
            if (snapshot is null)
            {
                if (kind == WorkspaceSnapshotKind.Named) controller.SetMessage("Open a workspace before saving a layout.");
                return (null, "Open a workspace before saving a layout.");
            }
            await (pendingSnapshotWrite = Task.WhenAll(Workspace.SaveAsync(snapshot), QueueFolderWrite()));
            if (!closing && kind == WorkspaceSnapshotKind.Named) controller.SetMessage($"Saved layout “{name}”.");
            return (snapshot.Info.Id, kind == WorkspaceSnapshotKind.Named ? $"Saved layout “{name}”." : "Snapshot saved.");
        }
        catch (Exception failure) when (IsMainSnapshotFailure(failure))
        {
            if (!closing) controller.SetMessage($"Could not save the layout. {failure.Message}");
            return (null, $"Could not save the layout. {failure.Message}");
        }
        finally { savingMainSnapshots--; }
    }

    internal WorkspaceWindowSnapshot? CaptureMainWindow()
    {
        var savedTabs = new List<WorkspaceTabSnapshot>();
        foreach (var id in snapshotTabIds.Keys.Where(id => tabs.FindView(id) is null).ToArray())
            snapshotTabIds.Remove(id);
        foreach (var tab in tabs.Views)
        {
            if (!layouts.TryGetValue(tab.ViewId, out var layout) &&
                !WorkspaceLayout.TryRestore(new WorkspacePane(tab.ViewId, tab.SessionId), tab.ViewId, out layout))
                continue;
            if (!snapshotTabIds.TryGetValue(tab.ViewId, out var savedId))
                snapshotTabIds[tab.ViewId] = savedId = Guid.NewGuid();
            savedTabs.Add(PaneWorkspaceSnapshotMapper.CaptureTab(savedId, layout, CaptureMainPane)
                with { DisplayName = screenNames.GetValueOrDefault(tab.ViewId) });
        }
        if (savedTabs.Count == 0) return null;
        var active = displayedTab is { } viewed && snapshotTabIds.TryGetValue(viewed, out var activeId)
            ? activeId : savedTabs[0].Id;
        var mode = WindowState switch
        {
            WindowState.Maximized => WorkspaceWindowMode.Maximized,
            WindowState.FullScreen => WorkspaceWindowMode.FullScreen,
            _ => WorkspaceWindowMode.Normal
        };
        var visible = screens.Root is { } tree && WorkspaceScreenLayoutOperations.Leaves(tree).All(snapshotTabIds.ContainsKey)
            ? ScreenLayoutState.Map(tree, id => snapshotTabIds[id]) : new WorkspaceScreenLeaf(active);
        return new WorkspaceWindowSnapshot(mainSnapshotWindow, mode, committedTheme.Name, active, savedTabs.ToArray(), visible);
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
        var font = source?.Terminal.TerminalFontSize;
        if (font is null && fontSizes.TryGetValue(pane.PaneId, out var savedFont)) font = savedFont;
        return new PaneSnapshotBinding(SnapshotProfiles.Contains(profile) ? profile : "generic", saved?.WorkingDirectoryId,
            font, generation == Guid.Empty ? null : generation, saved?.Session, paneNames.GetValueOrDefault(pane.PaneId));
    }

    private Task OpenMainLayoutAsync()
    {
        if (!closing) tools.Open("Layouts");
        return Task.CompletedTask;
    }

    private IReadOnlyList<WorkspacePaneRestore> PlanMainRestore(WorkspaceSnapshot snapshot, Guid? paneId)
    {
        var owner = controller.Connected
            ? new WorkspaceOwnerInventory(controller.Generation,
                controller.Sessions.Where(session => !session.Exited).Select(session => session.Id).ToHashSet(),
                controller.Sessions.Where(session => session.Exited).Select(session => session.Id).ToHashSet())
            : null;
        return WorkspaceRestorePlanner.Plan(snapshot, SnapshotProfiles, SnapshotThemes, owner, paneId);
    }

    private async Task<string> RestoreMainLayoutAsync(WorkspaceRestoreSelection selection)
    {
        try
        {
            if (closing) return "The workspace is closing.";
            if (selection.Snapshot.Info.WorkspaceId != Workspace.Id) return "This layout belongs to another workspace.";
            var plans = PlanMainRestore(selection.Snapshot, selection.PaneId);
            await WorkspaceRestoreCoordinator.OpenAsync(Workspace, selection, plans, () => closing);
            return selection.PaneId is null ? "Layout restored." : "Pane restored.";
        }
        catch (Exception failure) when (IsMainSnapshotFailure(failure))
        {
            var message = $"Could not open the saved layout. {failure.Message}";
            if (!closing) controller.SetMessage(message);
            return message;
        }
    }

    internal static async Task<WorkspaceAttachPlan> GetResumePlansAsync(WorkspaceSnapshot snapshot,
        CancellationToken token = default)
    {
        WorkspaceOwnerInventory? owner = null;
        try
        {
            await using var client = await SessionClient.OpenAsync(token);
            var sessions = await client.ListAsync(token);
            owner = new(client.Generation,
                sessions.Where(session => !session.Exited).Select(session => session.Id).ToHashSet(),
                sessions.Where(session => session.Exited).Select(session => session.Id).ToHashSet());
        }
        catch (Exception failure) when (!token.IsCancellationRequested &&
            failure is IOException or TimeoutException or OperationCanceledException)
        {
            System.Diagnostics.Trace.TraceWarning("Session inventory is unavailable: {0}", failure.Message);
        }
        token.ThrowIfCancellationRequested();
        return WorkspaceRestorePlanner.PlanAttachments(snapshot, SnapshotProfiles, SnapshotThemes, owner);
    }

    internal static async Task<TerminalWindow> OpenRestoredMainWindowAsync(WorkspaceWindowSnapshot saved,
        IReadOnlyList<WorkspacePaneRestore> plans, WorkspaceContext workspace, bool resume = false)
    {
        var prepared = await PrepareRestoredWindowAsync(saved, plans, workspace, resume);
        try
        {
            await prepared.Attach();
            prepared.Window.CompleteWorkspaceResume();
            return prepared.Window;
        }
        catch
        {
            await prepared.Window.CloseForRestoreRollbackAsync();
            throw;
        }
    }

    internal sealed record PreparedWindow(TerminalWindow Window, Func<Task> Attach);

    internal static async Task<PreparedWindow> PrepareRestoredWindowAsync(WorkspaceWindowSnapshot saved,
        IReadOnlyList<WorkspacePaneRestore> plans, WorkspaceContext workspace, bool resume)
    {
        var restored = new TerminalWindow(diagnostic: true, workspace: workspace) { restoringMainSnapshot = true };
        try
        {
            if (resume)
            {
                if (saved.Id == Guid.Empty) throw new InvalidDataException("Invalid saved window ID.");
                restored.mainSnapshotWindow = saved.Id;
            }
            return await restored.ShowRestoredMainWindowAsync(saved, plans, resume);
        }
        catch
        {
            await restored.CloseForRestoreRollbackAsync();
            throw;
        }
    }

    private async Task<PreparedWindow> ShowRestoredMainWindowAsync(WorkspaceWindowSnapshot saved, IReadOnlyList<WorkspacePaneRestore> plans,
        bool resume)
    {
        CommitTheme(TerminalTheme.All.Single(theme => theme.Name == saved.ThemeId));
        var pending = new List<PendingRestoredScreen>();
        var ids = new Dictionary<Guid, Guid>();
        foreach (var tab in saved.Tabs)
        {
            var screen = CreateRestoredScreen(tab, plans, preserveIds: resume);
            try { InstallRestoredScreen(screen); }
            catch
            {
                await DisposePendingScreenAsync(screen);
                throw;
            }
            pending.Add(screen);
            ids.Add(tab.Id, screen.ViewId);
            if (tab.Id == saved.ActiveTabId) restoredTabSelection = screen.ViewId;
        }

        screens.SetLayout(ScreenLayoutState.Map(saved.VisibleScreens(), id => ids[id]));
        WindowState = saved.Mode switch
        {
            WorkspaceWindowMode.Maximized => WindowState.Maximized,
            WorkspaceWindowMode.FullScreen => WindowState.FullScreen,
            _ => WindowState.Normal
        };
        entries = null;
        Refresh();
        Show();
        await controller.StartAsync();
        if (!controller.Connected)
            throw new InvalidOperationException($"The session host did not accept the window. {controller.Message}");
        return new PreparedWindow(this, async () =>
        {
            foreach (var screen in pending)
                await AttachRestoredScreenAsync(screen, allowPlaceholder: resume);
            if (!closing) controller.SetMessage("Layout opened. Take control of a live session or start a saved profile.");
        });
    }

    internal void CompleteWorkspaceResume()
    {
        restoringMainSnapshot = false;
        RefreshSessionTabs();
        if (!closing) ActiveTerminal.Focus();
    }

    private bool importingScreen;

    internal async Task<Guid> ImportScreenAsync(WorkspaceTabSnapshot tab, IReadOnlyList<WorkspacePaneRestore> plans)
    {
        if (closing || restoringMainSnapshot || importingScreen || !controller.Connected)
            throw new InvalidOperationException("The destination window is unavailable.");
        importingScreen = true;
        try
        {
            var screen = CreateRestoredScreen(tab, plans, preserveIds: true);
            try
            {
                await AttachRestoredScreenAsync(screen);
                InstallRestoredScreen(screen);
                return screen.ViewId;
            }
            catch
            {
                await DisposePendingScreenAsync(screen);
                throw;
            }
        }
        finally { importingScreen = false; }
    }

    private sealed record PendingRestoredPane(WorkspacePaneView View, WorkspacePaneSnapshot Binding);
    private sealed record PendingRestoredScreen(Guid ViewId, Guid? SavedId, WorkspaceLayout Layout,
        IReadOnlyDictionary<Guid, PendingRestoredPane> Panes, string? DisplayName);

    private PendingRestoredScreen CreateRestoredScreen(WorkspaceTabSnapshot tab, IReadOnlyList<WorkspacePaneRestore> plans,
        bool preserveIds)
    {
        ArgumentNullException.ThrowIfNull(tab);
        ArgumentNullException.ThrowIfNull(plans);
        if (tab.Id == Guid.Empty || tab.Root is null)
            throw new InvalidDataException("Invalid saved screen.");
        var layout = PaneWorkspaceSnapshotMapper.Restore(tab, plans);
        var metadata = PaneWorkspaceSnapshotMapper.EnumeratePanes(tab.Root).ToDictionary(pane => pane.Id);
        var states = plans.Where(plan => metadata.ContainsKey(plan.PaneId)).ToDictionary(plan => plan.PaneId);
        var tabId = Guid.NewGuid();
        var active = Guid.Empty;
        var pending = new Dictionary<Guid, PendingRestoredPane>();
        var root = RecreateRestoredNode(layout.Root);
        if (!WorkspaceLayout.TryRestore(root, active, out var restored)) throw new InvalidDataException("Invalid restored tab.");
        return new(tabId, preserveIds ? tab.Id : null, restored, pending, tab.DisplayName);

        WorkspaceNode RecreateRestoredNode(WorkspaceNode node)
        {
            Guid id = preserveIds ? node.Id : Guid.NewGuid();
            if (node is WorkspaceSplit branch)
                return new WorkspaceSplit(id, branch.Axis, branch.FirstPercent,
                    RecreateRestoredNode(branch.First), RecreateRestoredNode(branch.Second));
            var original = (WorkspacePane)node;
            var binding = metadata[original.PaneId];
            var state = states[original.PaneId].Status;
            var leaf = new WorkspacePane(id, original.SessionId);
            if (original.PaneId == layout.ActivePaneId) active = id;
            var view = new WorkspacePaneView(leaf, ActivateWorkspacePane, committedTheme)
            {
                ExpectedGeneration = binding.Session?.OwnerGeneration
            };
            view.Terminal.TerminalFontSize = binding.FontSizeDip ?? view.Terminal.TerminalFontSize;
            if (state != WorkspaceRestoreStatus.AttachAvailable) view.SetPlaceholder(ShellName(binding.ProfileId), state);
            pending.Add(id, new(view, binding));
            ConfigurePaneMenu(leaf, view);
            if (state != WorkspaceRestoreStatus.AttachAvailable)
                AddRecoveryActions(tabId, id, view, binding.Session);
            return leaf;
        }
    }

    private void InstallRestoredScreen(PendingRestoredScreen screen)
    {
        if (closing) throw new InvalidOperationException("The destination window is closing.");
        if (tabs.Views.Count >= 24) throw new InvalidDataException("The destination has reached its screen limit.");
        if (screen.SavedId is Guid saved)
        {
            var existing = layouts.Values.SelectMany(layout => NodeIds(layout.Root))
                .Concat(snapshotTabIds.Where(entry => tabs.FindView(entry.Key) is not null).Select(entry => entry.Value))
                .Append(mainSnapshotWindow).ToHashSet();
            if (!existing.Add(saved) || NodeIds(screen.Layout.Root).Any(id => !existing.Add(id)))
                throw new InvalidDataException("The destination already has one of these workspace IDs.");
        }
        if (screen.Panes.Keys.Any(id => panes.ContainsKey(id) || restoredPaneBindings.ContainsKey(id)))
            throw new InvalidDataException("The destination already has one of these panes.");

        layouts.Add(screen.ViewId, screen.Layout);
        tabs.AddRestoredView(screen.ViewId);
        if (screen.DisplayName is { } name) screenNames[screen.ViewId] = name;
        if (screen.SavedId is Guid id) snapshotTabIds.Add(screen.ViewId, id);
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

    private async Task AttachRestoredScreenAsync(PendingRestoredScreen screen, bool allowPlaceholder = false)
    {
        foreach (var leaf in screen.Layout.Panes)
        {
            if (closing) throw new InvalidOperationException("The destination window is closing.");
            if (leaf.SessionId is not Guid sessionId) continue;
            var pane = screen.Panes[leaf.PaneId];
            await pane.View.ConnectAsync();
            if (closing) throw new InvalidOperationException("The destination window is closing.");
            if (pane.View.Controller.Current is not { Exited: false, CanWrite: false } current ||
                current.Id != sessionId || pane.View.Controller.Generation != pane.Binding.Session?.OwnerGeneration)
            {
                if (!allowPlaceholder)
                    throw new InvalidOperationException($"Cannot attach to the saved terminal. {pane.View.Controller.Message}");
                await RecoverUnavailablePaneAsync(screen.ViewId, leaf.PaneId, sessionId, pane);
            }
        }
    }

    private static async Task DisposePendingScreenAsync(PendingRestoredScreen screen)
    {
        try { await Task.WhenAll(screen.Panes.Values.Select(pane => pane.View.DisposeAsync().AsTask())); }
        catch (Exception failure)
        {
            System.Diagnostics.Trace.TraceWarning("Tentative screen cleanup failed: {0}", failure.Message);
        }
    }

    private async Task<WorkspaceLayout?> StartRestoredMainProfileAsync(Guid tabId, Guid paneId, Func<bool>? stillConfirmed = null, string folder = "")
    {
        if (closing || splitting || restoringMainSnapshot || importingScreen || !restoredPaneBindings.TryGetValue(paneId, out var saved) ||
            !layouts.TryGetValue(tabId, out var layout) || !layout.Panes.Any(leaf => leaf.PaneId == paneId && leaf.SessionId is null))
            return null;
        if (saved.ProfileId == "generic" || !controller.Shells.Contains(saved.ProfileId))
        {
            controller.SetMessage("The saved profile is unavailable. Use the profile menu to choose another shell.");
            return null;
        }
        splitting = true;
        WorkspacePaneView? pending = null;
        try
        {
            await using var creator = new SessionController();
            await creator.StartAsync();
            if (closing || !creator.Connected || creator.Generation != controller.Generation ||
                !restoredPaneBindings.TryGetValue(paneId, out var binding) || binding != saved ||
                !layouts.TryGetValue(tabId, out var pendingLayout) || pendingLayout != layout || stillConfirmed?.Invoke() == false) return null;
            if (folder.Length > 0 && !AL.Session.Contracts.RecoveryFolder.IsAvailable(folder))
            {
                controller.SetMessage("Recovery folder unavailable. Review session recovery settings.");
                return null;
            }
            if (saved.Session is { } source) attemptedSavedProfileLinks.Add((creator.Generation, source));
            if (folder.Length > 0) await creator.CreateInFolderAsync(saved.ProfileId, (80, 24), folder, preferredDomain);
            else if (preferredDomain is { } domain) await creator.CreateInDomainAsync(saved.ProfileId, (80, 24), domain);
            else await creator.CreateAsync(saved.ProfileId, (80, 24));
            if (creator.Current is not { Exited: false } session)
            {
                controller.SetMessage(creator.Message);
                return null;
            }
            await creator.DetachAsync();
            var leaf = new WorkspacePane(paneId, session.Id);
            pending = new WorkspacePaneView(leaf, ActivateWorkspacePane, committedTheme)
            {
                ExpectedGeneration = creator.Generation
            };
            pending.Terminal.TerminalFontSize = saved.FontSizeDip ?? pending.Terminal.TerminalFontSize;
            await pending.ConnectAsync();
            if (closing || pending.Controller.Current is not { Exited: false, CanWrite: false } observed || observed.Id != session.Id ||
                !layouts.TryGetValue(tabId, out var current) || !current.Panes.Any(item => item.PaneId == paneId && item.SessionId is null) ||
                !current.TryBind(paneId, session.Id, out var next))
            {
                controller.SetMessage("The saved pane changed. The new session remains available in Overview.");
                return null;
            }
            if (!panes.TryGetValue(paneId, out var old)) return null;
            ConfigurePaneMenu(leaf, pending);
            restoredPaneBindings.Remove(paneId);
            ReplaceRecoveredPane(tabId, paneId, next, old, pending);
            pending = null;
            await old.DisposeAsync();
            MarkMainSnapshotDirty();
            return next;
        }
        finally
        {
            if (pending is not null) await pending.DisposeAsync();
            splitting = false;
        }
    }

    private bool TrySelectRestoredTab(Guid? viewId)
    {
        if (tabs.FindView(viewId) is not { IsRestored: true } tab) return false;
        if (restoredTabSelection != tab.ViewId) activeViewRevision++;
        restoredTabSelection = tab.ViewId;
        search.Dismiss(false);
        entries = null;
        Refresh();
        ActiveTerminal.Focus();
        MarkMainSnapshotDirty();
        return true;
    }

    private async Task<bool> TryCloseRestoredTabAsync(Guid viewId, bool terminate)
    {
        if (tabs.FindView(viewId) is not { IsRestored: true }) return false;
        if (terminate)
        {
            controller.SetMessage("Use the active pane's session controls to end its process.");
            return true;
        }
        var wasActive = restoredTabSelection == viewId;
        if (layouts.TryGetValue(viewId, out var layout))
            foreach (var pane in layout.Panes) restoredPaneBindings.Remove(pane.PaneId);
        var next = tabs.RemoveView(viewId);
        if (wasActive)
        {
            restoredTabSelection = null;
            activeViewRevision++;
        }
        await DisposeTabPanesAsync(viewId);
        if (wasActive && next is not null) await SelectViewAsync(next.ViewId);
        entries = null;
        Refresh();
        MarkMainSnapshotDirty();
        return true;
    }

    private static bool IsMainSnapshotFailure(Exception failure) =>
        failure is DbException or IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException;
}

