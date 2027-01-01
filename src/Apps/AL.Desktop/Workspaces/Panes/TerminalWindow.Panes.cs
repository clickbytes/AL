using AL.Session.Contracts;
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
    private Dictionary<Guid, Pane> panes => paneState.Views;
    private readonly PaneIdentities identities = new();
    private Dictionary<Guid, string> paneNames => identities.Names;
    private Dictionary<Guid, int> fontSizes => identities.FontSizes;
    private Dictionary<Guid, WorkspacePaneSnapshot> restoredPaneBindings => identities.Saved;
    private Dictionary<Guid, ConnectionProfile> sshProfiles => identities.Connections;
    private readonly PaneHeader primaryPaneHeader;
    private PaneInputController paneInput = null!;
    private readonly Border workspaceSurface = new();
    private Guid? displayedTab => paneState.DisplayedScreen;
    private readonly PaneZoomState paneZoom = new();
    private WorkspaceLayout? ActiveLayout => paneState.ActiveLayout;
    private Pane? ActivePane => paneState.ActivePane;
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

    private Pane PreparePane(WorkspacePane leaf, Guid generation)
    {
        var view = new Pane(leaf, ActivateWorkspacePane, committedTheme, InputScopes, PaneAgents.Of(Services))
            { ExpectedGeneration = generation };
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
        return primaryPaneContent;
    }

    private IReadOnlyDictionary<Guid, string> DisplayedPaneNames(WorkspaceLayout layout) =>
        PaneDisplayNames.Resolve(layout.Panes.Select(leaf =>
        {
            var id = leaf.PaneId;
            var session = id == PrimaryViewId ? controller.Current : panes.GetValueOrDefault(id)?.Controller.Current;
            var account = session is null ? null : Services.Accounts.LabelFor(session.Id);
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
            () => ActivateTarget() ? RunCommandAsync(WorkspaceActionIds.PaneClose) : Task.CompletedTask);
    }

    private bool ActivatePane(PaneHeader header, Func<Guid?> getId)
    {
        if (controller.Busy || getId() is not Guid id || ResolveHeader(id) != header) return false;
        ActivateWorkspacePane(id);
        return ActiveLayout?.ActivePaneId == id;
    }

    private void OpenPaneSearch()
    {
        if (palette.IsVisible) palette.Dismiss();
        if (alcPanel.IsVisible) alcPanel.Dismiss();
        _ = UiCommand.RunAsync(() => RunCommandAsync(WorkspaceActionIds.Find), "Find in terminal");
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
        Shortcut = action => bindings.Gesture(action)
    });

    private Task ShowReadOnlyCopyAsync() =>
        displayedTab is Guid screen && ActiveLayout is { } layout && ActiveController.Current is { Exited: false } live
            ? ObserveTerminalAsync(screen, layout.ActivePaneId, live.Id, controller.Generation) : Task.CompletedTask;

    private PaneHeader? ResolveHeader(Guid id)
    {
        if (closing || Phases.IsChangingLayout) return null;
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

    private void ConfigurePaneMenu(WorkspacePane pane, Pane view)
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
        CreatePaneMenu(new ShownPane(this, view)).Attach(view.Header, view);
    }

    private void SwapWithNext(Guid id)
    {
        if (ActiveLayout is not { } layout) return;
        var target = layout.Panes.SkipWhile(item => item.PaneId != id).Skip(1).FirstOrDefault() ?? layout.Panes[0];
        if (layout.TrySwap(id, target.PaneId, out var changed)) ShowPaneLayout(changed);
    }

    /// <summary>Opens another window with a pane of its own for the terminal, or leaves none behind.</summary>
    private async Task<Pane?> OpenPaneDestinationAsync(Guid paneId, SessionInfo session, Guid generation,
        int? fontSize, Func<bool> sourceCurrent)
    {
        var target = new TerminalWindow(diagnostic: true, workspace: Workspace, services: Services)
            { WindowState = WindowState.Maximized, PaneConnecting = PaneConnecting };
        PaneConnecting?.Invoke(target.controller);
        Pane? moved = null;
        var opened = false;
        bool Attached() => moved?.Controller.Current is { Exited: false } live && live.Id == session.Id;
        try
        {
            await target.controller.StartAsync();
            if (!sourceCurrent() || !target.controller.Connected || target.controller.Generation != generation) return null;
            await target.OpenScreenAsync(PaneStart.Existing(session), installed: pane =>
            {
                moved = pane;
                identities.Copy(paneId, session.Id, target.identities, pane.PaneId, fontSize: null);
                if (fontSize is int size) pane.SetFontSize(size, isOverride: true);
            });
            if (!sourceCurrent() || target.closing || !Attached() ||
                WorkspaceWindowLimit.Refusal(Workspace) is not null) return null;
            target.RefreshTerminalStyle(session.Id);
            target.MarkMainSnapshotDirty();
            target.Show();
            opened = !target.closing && sourceCurrent() && Attached();
            return opened ? moved : null;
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

    // The other window attaches first, so a move that fails leaves this one as it was.
    private async Task MovePaneToNewWindowAsync(Pane view)
    {
        var id = view.PaneId;
        if (closing || Phases.IsChangingLayout || controller.Busy || displayedTab is not Guid source ||
            ActiveLayout is not { } layout || panes.GetValueOrDefault(id) != view ||
            view.Controller.Current is not { Exited: false } session || RefuseAnotherWindow()) return;
        var generation = view.Controller.Generation;
        var writer = view.Controller.ActiveWriter;
        var revision = navigation.Revision;
        bool SourceCurrent() => !closing && displayedTab == source && navigation.Revision == revision &&
            layouts.GetValueOrDefault(source) == layout && panes.GetValueOrDefault(id) == view &&
            view.Controller.Generation == generation && view.Controller.ActiveWriter == writer &&
            view.Controller.Current is { Exited: false } live && live.Id == session.Id && live.Epoch == session.Epoch;

        using var moving = Phases.Enter(WindowPhase.Moving, Refuse);
        if (moving is null) return;
        if (await OpenPaneDestinationAsync(id, session, generation, view.FontSizeOverride, SourceCurrent)
            is not { } moved) return;
        // Leaving the terminal gives up the right to write, which the pane in the other window then takes.
        await view.Controller.DetachAsync(session.Id);
        if (closing || view.Controller.Current is not null || panes.GetValueOrDefault(id) != view) return;
        if (layouts.GetValueOrDefault(source) is { Panes.Count: 1 }) await TryCloseRestoredTabAsync(source);
        else await RemovePaneAsync(id, source);
        if (writer is not null) await moved.Controller.ClaimIfFreeAsync();
        MarkMainSnapshotDirty();
        RememberMovedLayout();
        moved.FocusTerminal();
    }

    // The moved pane has a new ID in its new window. An older known state would bring the terminal back here too.
    private void RememberMovedLayout()
    {
        if (((IWorkspaceWindow)this).CanCapture) KnownWindowStates.Capture(this);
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
