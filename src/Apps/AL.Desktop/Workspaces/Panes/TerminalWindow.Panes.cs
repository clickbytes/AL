using AL.Workspaces;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private readonly WindowPaneState paneState = new();
    private Dictionary<Guid, WorkspaceLayout> layouts => paneState.Layouts;
    private Dictionary<Guid, WorkspacePaneView> panes => paneState.Views;
    private readonly PaneIdentities identities = new();
    private Dictionary<Guid, string> paneNames => identities.Names;
    private Dictionary<Guid, int> fontSizes => identities.FontSizes;
    private Dictionary<Guid, WorkspacePaneSnapshot> restoredPaneBindings => identities.Saved;
    private Dictionary<Guid, ConnectionProfile> sshProfiles => identities.Connections;
    private readonly PaneHeader primaryPaneHeader;
    private PaneInputController paneInput = null!;
    private readonly Border workspaceSurface = new();
    private Guid? displayedTab => paneState.DisplayedScreen;
    private bool splitting;
    private readonly PaneZoomState paneZoom = new();
    private WorkspaceLayout? ActiveLayout => paneState.ActiveLayout;
    private WorkspacePaneView? ActivePane => paneState.ActivePane;
    private SessionController ActiveController => paneState.ResolveController(controller);
    private TerminalView ActiveTerminal => paneState.ResolveTerminal(terminal);

    private readonly Border primaryPaneContent = new() { Name = "PrimaryPaneOutline", BorderThickness = new Thickness(1) };
    private readonly SolidColorBrush primaryPaneFocus = new();
    private readonly PaneFooter primaryFooter = new();

    /// <summary>Connects split and restored panes to a substitute host during desktop checks.</summary>
    internal Action<SessionController>? PaneConnecting { get; set; }

    private SessionController NewPaneController()
    {
        var created = new SessionController();
        PaneConnecting?.Invoke(created);
        return created;
    }

    private WorkspacePaneView PreparePane(WorkspacePane leaf, Guid generation)
    {
        var view = new WorkspacePaneView(leaf, ActivateWorkspacePane, committedTheme) { ExpectedGeneration = generation };
        PaneConnecting?.Invoke(view.Controller);
        return view;
    }

    private Control BuildPrimaryPane()
    {
        paneInput = new PaneInputController(this, paneState, ResolveHeader, FocusPane, ShowPaneLayout);
        primaryPaneHeader.TrackKeyboardFocus(terminal);
        DockPanel.SetDock(primaryPaneHeader, Dock.Top);
        primaryFooter.Bind(terminal.Feedback);
        primaryPaneContent.Child = new DockPanel
        {
            Children = { primaryPaneHeader, primaryFooter, BuildTerminalArea() }
        };
        BindHeader(primaryPaneHeader, () => PrimaryViewId);
        CreatePaneMenu(new FirstPane(this)).Attach(primaryPaneHeader, terminal);
        return primaryPaneContent;
    }

    private IReadOnlyDictionary<Guid, string> DisplayedPaneNames(WorkspaceLayout layout) =>
        PaneDisplayNames.Resolve(layout.Panes.Select(leaf =>
        {
            var id = leaf.PaneId;
            var session = id == PrimaryViewId ? controller.Current : panes.GetValueOrDefault(id)?.Controller.Current;
            var account = session is null ? null : AgentAccounts.Shared.LabelFor(session.Id);
            return (id, paneNames.GetValueOrDefault(id) is { } name ? AgentPaneTitle.Named(name, account) : null,
                session is null ? null : AgentPaneTitle.Compose(session.Shell, account));
        }));

    private void RefreshPrimaryPaneHeader()
    {
        var primary = PrimaryViewId;
        var primaryName = primary is Guid id ? paneNames.GetValueOrDefault(id) : null;
        foreach (var screen in screenViews.Keys)
        {
            if (!layouts.TryGetValue(screen, out var layout)) continue;
            var displayNames = DisplayedPaneNames(layout);
            foreach (var leaf in layout.Panes)
            {
                var name = displayNames.GetValueOrDefault(leaf.PaneId);
                if (leaf.PaneId == primary) primaryName = name;
                if (panes.TryGetValue(leaf.PaneId, out var pane)) pane.SetDisplayName(name);
            }
        }
        primaryPaneHeader.IsVisible = primary is Guid view && screenViews.ContainsKey(view);
        var active = primaryPaneHeader.IsVisible && primary == ActiveLayout?.ActivePaneId;
        primaryPaneContent.BorderBrush = active ? primaryPaneFocus : ThemeBorder;
        primaryPaneHeader.DisplayName = primaryName;
        if (primaryPaneHeader.IsVisible)
            primaryPaneHeader.Update(controller, active);
        MarkZoomedPane();
    }

    private void BindHeader(PaneHeader header, Func<Guid?> getId)
    {
        paneInput.Bind(header, getId);
        header.BindResources(anchor =>
        {
            if (getId() is Guid id && ResolveHeader(id) == header)
                ShowPaneResources(id, anchor, settings.Current.ResourceHeader == ResourceHeaderMode.Off
                    ? ResourceHistoryMetric.Cpu : ResourceHistoryMetric.Both);
        });
        bool ActivateTarget() => ActivatePane(header, getId);

        header.BindTools(axis => ActivateTarget() ? SplitWorkspaceAsync(axis) : Task.CompletedTask,
            (items, axis) => FillSplitMenu(items, axis, ActivateTarget),
            () => ActivateTarget() ? CloseActivePaneAsync() : Task.CompletedTask);
    }

    private bool ActivatePane(PaneHeader header, Func<Guid?> getId)
    {
        if (controller.Busy || getId() is not Guid id || ResolveHeader(id) != header) return false;
        ActivateWorkspacePane(id);
        return ActiveLayout?.ActivePaneId == id;
    }

    private void OpenPaneSearch()
    {
        if (ActiveController.Current is not { } current) return;
        if (palette.IsVisible) palette.Dismiss();
        if (alcPanel.IsVisible) alcPanel.Dismiss();
        search.Open(ActiveTerminal, $"{ShellName(current.Shell)} · {current.ProcessId}");
    }

    private PaneMenu CreatePaneMenu(IPaneHandle pane) => new(pane, new PaneMenuCommands
    {
        PaneCount = id => layouts.Values.FirstOrDefault(layout => layout.Panes.Any(leaf => leaf.PaneId == id))
            ?.Panes.Count ?? 1,
        HostReady = () => controller.Connected,
        Find = OpenPaneSearch,
        Locations = location => CommandsForLocation(pane, location),
        Context = hit => MenuContext(pane, hit),
        ContextKey = () => ActiveTerminal == pane.Terminal && !BlocksTerminalInput
            ? ShowContextAsync(pane.Terminal) : Task.CompletedTask,
        Split = SplitWorkspaceAsync,
        FillAgents = (items, axis, select) => FillAgentSplits(items, axis, select),
        SshProfiles = () => connectionProfiles.Where(item => item.Protocol == ConnectionProtocol.Ssh).ToArray(),
        ConnectSsh = (profile, axis) => ActiveLayout is { } layout
            ? ConnectProfileAsync(profile, axis, displayedTab, layout.ActivePaneId) : Task.CompletedTask,
        IsZoomed = id => displayedTab is Guid screen && paneZoom.IsZoomed(screen, id),
        Zoom = () => ActiveLayout is { } layout
            ? TogglePaneZoomAsync(layout, layout.ActivePaneId) : Task.CompletedTask,
        OtherScreens = OtherScreens,
        ShowCopy = ShowReadOnlyCopyAsync,
        Rename = () => displayedTab is Guid screen && ActiveLayout is { } layout
            ? RenameNodeAsync(screen, layout.ActivePaneId) : Task.CompletedTask,
        Ends = true,
        Shortcut = action => bindings.Gesture(action)
    });

    private Task ShowReadOnlyCopyAsync() =>
        displayedTab is Guid screen && ActiveLayout is { } layout && ActiveController.Current is { Exited: false } live
            ? ObserveTerminalAsync(screen, layout.ActivePaneId, live.Id, controller.Generation) : Task.CompletedTask;

    private PaneHeader? ResolveHeader(Guid id)
    {
        if (closing || splitting || restoringMainSnapshot || importingScreen) return null;
        return panes.TryGetValue(id, out var view) ? view.Header : PrimaryViewId == id ? primaryPaneHeader : null;
    }

    private void FocusPane(Guid id)
    {
        if (closing) return;
        // Rebuilding a zoomed layout can restore the old terminal's keyboard focus.
        // Finish that rebuild before selecting the destination pane.
        if (displayedTab is Guid tab && ActiveLayout is { } layout &&
            layout.ActivePaneId != id && paneZoom.Restore(tab)) RenderPaneZoom();
        ActivateWorkspacePane(id);
        if (ActiveLayout?.ActivePaneId == id) ActiveTerminal.Focus();
    }

    private bool CancelPaneDrag() => paneInput.CancelDrag();

    private WorkspaceNode? VisiblePaneTree => VisiblePanes.Project(screens.Visible, layouts) ?? ActiveLayout?.Root;

    private Task FocusVisiblePaneAsync(WorkspaceNode? captured, Guid destination)
    {
        if (!closing && captured is not null && captured == VisiblePaneTree) FocusPane(destination);
        return Task.CompletedTask;
    }

    private Task ResizePaneAsync(WorkspaceLayout captured, Guid paneId, PaneDirection direction)
    {
        if (closing || !WorkspaceActionTarget.IsCurrent(captured, ActiveLayout, paneId) ||
            !captured.TryResizeToward(paneId, direction, WorkspaceLayout.ResizeStep, out var next)) return Task.CompletedTask;
        ShowPaneLayout(next);
        return Task.CompletedTask;
    }

    private Task EqualizePaneSplitsAsync(WorkspaceLayout captured, Guid paneId)
    {
        if (closing || !WorkspaceActionTarget.IsCurrent(captured, ActiveLayout, paneId) || !captured.TryEqualize(out var next)) return Task.CompletedTask;
        ShowPaneLayout(next);
        return Task.CompletedTask;
    }

    private Task TogglePaneZoomAsync(WorkspaceLayout captured, Guid paneId)
    {
        if (closing || !WorkspaceActionTarget.IsCurrent(captured, ActiveLayout, paneId)) return Task.CompletedTask;
        if (displayedTab is not Guid tab) return Task.CompletedTask;
        paneZoom.Toggle(tab, paneId);
        RenderPaneZoom();
        return Task.CompletedTask;
    }

    private void RenderPaneZoom()
    {
        if (displayedTab is not Guid tab || ActiveLayout is not { } layout || !screenViews.TryGetValue(tab, out var view)) return;
        view.ShowLayout(paneZoom.Display(tab, layout));
        MarkZoomedPane();
    }

    private void MarkZoomedPane()
    {
        bool Zoomed(Guid? pane) => displayedTab is Guid screen && pane is Guid id && paneZoom.IsZoomed(screen, id);
        primaryPaneHeader.IsZoomed = Zoomed(PrimaryViewId);
        foreach (var (id, view) in panes) view.Header.IsZoomed = Zoomed(id);
    }

    private void ConfigurePaneMenu(WorkspacePane pane, WorkspacePaneView view)
    {
        view.TextSizeActionHandler = action =>
        {
            if (!BlocksTerminalInput) ApplyPaneTextSizeAction(pane.PaneId, action);
        };
        view.Terminal.SetInputPreferences(TerminalInputOptions.From(bindings, settings.Current));
        view.Controller.Reported += ReportFromTerminal;
        view.Controller.TerminalEnded += ended =>
        {
            if (panes.GetValueOrDefault(pane.PaneId) != view) return;
            var screen = layouts.FirstOrDefault(pair => pair.Value.Panes.Any(leaf => leaf.PaneId == pane.PaneId)).Key;
            if (screen != Guid.Empty)
                ShowPaneEnd(screen, pane.PaneId, ended.Session, ended.Generation, ended.End, ended.Last);
        };
        if (currentAppearance is { } appearance) view.SetFontFamily(appearance.TerminalFamily);
        view.SetFontSize(settings.TerminalFontSize, isOverride: false);
        BindHeader(view.Header, () => pane.PaneId);
        view.Header.ShowShortcuts(bindings);
        CreatePaneMenu(new SplitPane(this, pane.PaneId, view)).Attach(view.Header, view);
    }

    private void SwapWithNext(Guid id)
    {
        if (ActiveLayout is not { } layout) return;
        var target = layout.Panes.SkipWhile(item => item.PaneId != id).Skip(1).FirstOrDefault() ?? layout.Panes[0];
        if (layout.TrySwap(id, target.PaneId, out var changed)) ShowPaneLayout(changed);
    }

    private async Task<TerminalWindow?> OpenPaneDestinationAsync(Guid session, Guid generation, Func<bool> sourceCurrent)
    {
        var target = new TerminalWindow(diagnostic: true, workspace: Workspace) { WindowState = WindowState.Maximized };
        var opened = false;
        try
        {
            await target.controller.StartAsync();
            if (!sourceCurrent() || !target.controller.Connected || target.controller.Generation != generation) return null;
            await target.controller.AttachAsync(session, expectedGeneration: generation);
            if (!sourceCurrent() || target.closing || target.controller.Generation != generation ||
                target.controller.Current is not { Exited: false } attached || attached.Id != session) return null;
            if (WorkspaceWindowLimit.Refusal(Workspace) is not null) return null;
            target.Show();
            opened = !target.closing && sourceCurrent() && target.controller.Current?.Id == session;
            return opened ? target : null;
        }
        finally
        {
            if (!opened)
            {
                await target.CloseForRestoreRollbackAsync();
                if (sourceCurrent())
                    Notify(WorkspaceWindowLimit.Refusal(Workspace) ?? "The destination could not show the terminal.", NoticeSeverity.Warning);
            }
        }
    }

    private bool RefuseAnotherWindow()
    {
        if (WorkspaceWindowLimit.Refusal(Workspace) is not { } refusal) return false;
        Notify(refusal, NoticeSeverity.Warning);
        return true;
    }

    private async Task MovePrimaryPaneAsync(bool newWindow)
    {
        if (closing || splitting || importingScreen || restoringMainSnapshot || controller.Busy ||
            controller.Current is not { Exited: false } session || displayedTab is not Guid tab || PrimaryViewId != tab ||
            ActiveLayout is not { } layout || layout.ActivePaneId != tab || (!newWindow && layout.Panes.Count == 1)) return;
        if (newWindow && RefuseAnotherWindow()) return;
        var generation = controller.Generation;
        var writer = controller.ActiveWriter;
        var revision = navigation.Revision;
        bool SourceCurrent() => !closing && !controller.Busy && navigation.Revision == revision &&
            controller.Generation == generation && controller.ActiveWriter == writer && displayedTab == tab &&
            ActiveLayout == layout && controller.Current is { Exited: false } live &&
            live.Id == session.Id && live.Epoch == session.Epoch;

        int? fontSize = fontSizes.TryGetValue(tab, out var size) ? size : null;
        splitting = true;
        try
        {
            if (newWindow)
            {
                if (await OpenPaneDestinationAsync(session.Id, generation, SourceCurrent) is not { } target) return;
                CopyPaneIdentity(target, tab, session.Id, fontSize);
                await controller.DetachAsync(session.Id);
                if (closing || !controller.Connected || controller.Generation != generation || controller.Current is not null ||
                    layouts.GetValueOrDefault(tab) != layout || tabs.FindView(tab)?.SessionId != session.Id) return;
            }

            if (layouts.TryGetValue(tab, out var current) && current.TryClose(tab, out var remainder))
            {
                layouts[tab] = remainder;
                tabs.KeepLayoutWithoutPrimary(tab);
                if (newWindow) navigation.RestoredScreen = tab;
            }
            else
            {
                tabs.RemoveView(tab);
                layouts.Remove(tab);
            }
            navigation.ViewChanged();
            navigation.Invalidate();
            Refresh();
            // The refresh gave the terminal its new screen in this window.
            if (!newWindow) CopyPaneIdentity(this, tab, session.Id, fontSize);
            identities.Forget(tab);
            MarkMainSnapshotDirty();
            RememberMovedLayout();
            ActiveTerminal.Focus();
        }
        finally { splitting = false; }
    }

    private async Task MovePaneAsync(WorkspacePane pane, bool newWindow)
    {
        if (closing || splitting || importingScreen || restoringMainSnapshot || controller.Busy ||
            displayedTab is not Guid source || ActiveLayout is not { } layout || !layout.Panes.Contains(pane) ||
            pane.SessionId is not Guid session || !panes.TryGetValue(pane.PaneId, out var view) ||
            view.Controller.Current is not { Exited: false } originalSession || originalSession.Id != session) return;
        if (newWindow && RefuseAnotherWindow()) return;
        var generation = view.Controller.Generation;
        var writer = view.Controller.ActiveWriter;
        var revision = navigation.Revision;
        bool StillBound() => !closing && layouts.GetValueOrDefault(source) == layout &&
            panes.GetValueOrDefault(pane.PaneId) == view && view.Controller.Generation == generation &&
            view.Controller.ActiveWriter == writer && view.Controller.Current is { Exited: false } live &&
            live.Id == session && live.Epoch == originalSession.Epoch;
        bool SourceCurrent() => displayedTab == source && revision == navigation.Revision && StillBound();

        splitting = true;
        try
        {
            var target = this;
            if (newWindow)
            {
                if (await OpenPaneDestinationAsync(session, generation, SourceCurrent) is not { } opened) return;
                target = opened;
            }
            else
            {
                // Attaching the primary intentionally changes the displayed screen.
                ClearRestoredSelection();
                await controller.AttachAsync(session, keepTabs: true, expectedGeneration: generation);
                if (!StillBound() || controller.Generation != generation ||
                    controller.Current is not { Exited: false } attached || attached.Id != session)
                {
                    if (!closing) Notify("The destination could not show the terminal.", NoticeSeverity.Failure);
                    return;
                }
            }
            CopyPaneIdentity(target, pane.PaneId, session, view.FontSizeOverride);
            if (layouts.TryGetValue(source, out var original) && original.Panes.Count == 1)
                await TryCloseRestoredTabAsync(source);
            else
                await RemovePaneAsync(pane.PaneId, source);
            MarkMainSnapshotDirty();
            RememberMovedLayout();
            target.ActiveTerminal.Focus();
        }
        finally { splitting = false; }
    }

    // The moved pane has a new ID in its new window. An older known state would bring the terminal back here too.
    private void RememberMovedLayout()
    {
        if (((IWorkspaceWindow)this).CanCapture) KnownWindowStates.Capture(this);
    }

    private void CopyPaneIdentity(TerminalWindow target, Guid id, Guid session, int? fontSize)
    {
        if (target.PrimaryViewId is not Guid destination) return;
        identities.Copy(id, session, target.identities, destination, fontSize);
        target.RefreshTerminalStyle(target.controller.Current?.Id);
        target.MarkMainSnapshotDirty();
        target.Refresh();
    }

    private async Task<bool> RemovePaneAsync(Guid id, Guid? source = null)
    {
        if ((source ?? displayedTab) is not Guid tab ||
            !paneState.TryRemove(tab, id, out var next, out var pane)) return false;
        identities.Forget(id);
        pane.Controller.Changed -= RefreshActivePane;
        navigation.ViewChanged();
        search.Dismiss(false);
        if (tab == displayedTab)
        {
            ShowPaneLayout(next);
            Refresh();
            ActiveTerminal.Focus();
        }
        MarkMainSnapshotDirty();
        await pane.DisposeAsync();
        return true;
    }

    private void ScheduleExitedPane(Guid screen, Guid pane, bool wasDisplayed)
    {
        var adjacent = tabs.AdjacentView(screen, 1)?.ViewId;
        // Disposal waits for the output reader. Let it finish reporting the exit first.
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            _ = UiCommand.RunAsync(CloseExitedAsync, "Close exited terminal"));

        async Task CloseExitedAsync()
        {
            // The close that ended this terminal removes the pane itself.
            var close = panesClosing.Finished(pane);
            var ours = !close.IsCompleted;
            await close;
            if (closing || ours && tabs.FindView(screen) is null) return;
            if (layouts.TryGetValue(screen, out var layout))
            {
                if (!layout.Panes.Any(leaf => leaf.PaneId == pane)) return;
                if (layout.Panes.Count > 1)
                {
                    if (panes.ContainsKey(pane)) await RemovePaneAsync(pane, screen);
                    else if (layout.TryClose(pane, out var remaining))
                    {
                        layouts[screen] = remaining;
                        tabs.KeepLayoutWithoutPrimary(screen);
                        if (wasDisplayed && displayedTab is null) navigation.RestoredScreen = screen;
                        navigation.Invalidate();
                        Refresh();
                        MarkMainSnapshotDirty();
                    }
                    return;
                }
            }
            tabs.RemoveView(screen);
            if (navigation.RestoredScreen == screen) navigation.RestoredScreen = null;
            await DisposeTabPanesAsync(screen);
            if (closing) return;
            navigation.Invalidate();
            Refresh();
            if (wasDisplayed && displayedTab is null && adjacent != screen && tabs.FindView(adjacent) is not null)
                await SelectViewAsync(adjacent);
            // As after a close: a session whose last screen went has none, and its saved layout says so.
            sessionEmptied |= tabs.Views.Count == 0;
            MarkMainSnapshotDirty();
        }
    }

    private async Task DisposeTabPanesAsync(Guid tab)
    {
        snapshotMap.Remove(tab);
        screenOrigins.Remove(tab);
        screenNames.Remove(tab);
        if (!layouts.Remove(tab, out var layout)) return;
        var pending = new List<Task>();
        foreach (var leaf in layout.Panes)
        {
            identities.Forget(leaf.PaneId);
            if (panes.Remove(leaf.PaneId, out var pane))
            {
                pane.Controller.Changed -= RefreshActivePane;
                pending.Add(pane.DisposeAsync().AsTask());
            }
        }
        await Task.WhenAll(pending);
    }

    private void RefreshActivePane()
    {
        if (!closing) Refresh();
    }
}
