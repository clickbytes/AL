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
    private readonly PaneHeader primaryPaneHeader = new() { IsVisible = false };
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
    private IReadOnlyDictionary<Guid, string> activePaneDisplayNames = new Dictionary<Guid, string>();

    private Control BuildPrimaryPane()
    {
        paneInput = new PaneInputController(this, paneState, ResolveHeader, FocusPane, ShowPaneLayout);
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
            if (screen == displayedTab) activePaneDisplayNames = displayNames;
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
        bool ActivateTarget()
        {
            if (controller.Busy || getId() is not Guid id || ResolveHeader(id) != header)
                return false;
            ActivateWorkspacePane(id);
            return ActiveLayout?.ActivePaneId == id;
        }

        header.BindTools(() =>
        {
            if (!ActivateTarget() || ActiveController.Current is not { } current) return;
            if (palette.IsVisible) palette.Dismiss();
            if (alcPanel.IsVisible) alcPanel.Dismiss();
            search.Open(ActiveTerminal, $"{ShellName(current.Shell)} · {current.ProcessId}");
        }, axis => ActivateTarget() ? SplitWorkspaceAsync(axis) : Task.CompletedTask,
        () =>
        {
            if (!ActivateTarget() || ActiveLayout is not { } layout) return Task.CompletedTask;
            if (ActivePane is null) return MovePrimaryPaneAsync(true);
            return MovePaneAsync(layout.Panes.Single(leaf => leaf.PaneId == layout.ActivePaneId), true);
        }, () => ActivateTarget() ? DetachHeaderPaneAsync() : Task.CompletedTask);
    }

    private async Task DetachHeaderPaneAsync()
    {
        if (displayedTab is not Guid tab || ActiveLayout is not { } layout) return;
        if (layout.Panes.Count == 1)
        {
            await CloseViewAsync(tab, false);
            return;
        }
        if (ActivePane is not null)
        {
            await RemovePaneAsync(layout.ActivePaneId);
            return;
        }
        if (controller.Current is not { } primary || PrimaryViewId != tab || !layout.TryClose(tab, out var remaining)) return;
        var generation = controller.Generation;
        await controller.DetachAsync(primary.Id);
        if (closing || !controller.Connected || controller.Generation != generation || controller.Current is not null ||
            layouts.GetValueOrDefault(tab) != layout || tabs.FindView(tab)?.SessionId != primary.Id) return;
        layouts[tab] = remaining;
        tabs.KeepLayoutWithoutPrimary(tab);
        navigation.RestoredScreen = tab;
        navigation.ViewChanged();
        navigation.Invalidate();
        Refresh();
        MarkMainSnapshotDirty();
        ActiveTerminal.Focus();
    }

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
            layout.ActivePaneId != id && layout.Panes.Any(p => p.PaneId == id) &&
            paneZoom.Restore(tab)) RenderPaneZoom();
        ActivateWorkspacePane(id);
        if (ActiveLayout?.ActivePaneId == id) ActiveTerminal.Focus();
    }

    private bool CancelPaneDrag() => paneInput.CancelDrag();
    private bool MovePaneFocus(KeyEventArgs e) => paneInput.MoveFocus(e);

    private Task FocusPaneDirectionAsync(WorkspaceLayout captured, Guid paneId, PaneDirection direction)
    {
        if (closing || !WorkspaceActionTarget.IsCurrent(captured, ActiveLayout, paneId)) return Task.CompletedTask;
        var target = captured.DirectionalNeighbor(paneId, direction);
        if (target is not null) FocusPane(target.PaneId);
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
    }

    private async Task SplitWorkspaceAsync(WorkspaceAxis axis)
    {
        if (splitting || closing || importingScreen || restoringMainSnapshot || !controller.Connected ||
            displayedTab is not Guid tab || ActiveLayout is not { } layout) return;
        var shell = defaultShell ?? WorkspaceTabs.Preferred(controller.Shells);
        if (layout.Panes.Count >= WorkspaceLayout.MaximumPanes || shell is null ||
            !ShellSelection.CanStart(shell, controller.Shells))
        {
            controller.SetMessage("Choose an available shell and leave room for a new pane.");
            return;
        }
        var generation = controller.Generation;
        var revision = navigation.Revision;
        var domain = preferredDomain;
        bool Current() => !closing && controller.Connected && controller.Generation == generation &&
            displayedTab == tab && navigation.Revision == revision && ActiveLayout == layout && preferredDomain == domain;

        splitting = true;
        try
        {
            await using var split = new PaneSplitOperation(layout, axis, generation, shell, domain, starter: Shells);
            var next = await split.PrepareAsync(Current,
                leaf => new WorkspacePaneView(leaf, ActivateWorkspacePane, committedTheme) { ExpectedGeneration = generation },
                message => { if (!closing) controller.SetMessage(message); });
            if (next is null || !Current() || split.Install(paneState, next, ConfigurePaneMenu) is not { } pane) return;
            pane.Controller.Changed += RefreshActivePane;
            ShowPaneLayout(next);
            // Rebuilding the visual tree can restore focus to the old terminal,
            // activating its pane again through GotFocus. Select the split once.
            if (displayedTab != tab || panes.GetValueOrDefault(pane.PaneId) != pane) return;
            ActivateWorkspacePane(pane.PaneId);
            await pane.Controller.ClaimIfFreeAsync();
            if (!closing && displayedTab == tab && ActivePane == pane) pane.FocusTerminal();
        }
        finally { splitting = false; }
    }

    private void ConfigurePaneMenu(WorkspacePane pane, WorkspacePaneView view)
    {
        view.TextSizeActionHandler = action =>
        {
            if (!BlocksTerminalInput) ApplyPaneTextSizeAction(pane.PaneId, action);
        };
        view.Terminal.SetInputPreferences(bindings, settings.Current.CtrlWheelZoom);
        view.Controller.TerminalEnded += session =>
        {
            if (view.Controller.Current?.Id != session || panes.GetValueOrDefault(pane.PaneId) != view) return;
            var screen = layouts.FirstOrDefault(pair => pair.Value.Panes.Any(leaf => leaf.PaneId == pane.PaneId)).Key;
            if (screen != Guid.Empty) ScheduleExitedPane(screen, pane.PaneId, displayedTab == screen);
        };
        if (currentAppearance is { } appearance) view.SetFontFamily(appearance.TerminalFamily);
        view.SetFontSize(settings.TerminalFontSize, isOverride: false);
        BindHeader(view.Header, () => pane.PaneId);
        bool SelectSource()
        {
            if (ResolveHeader(pane.PaneId) != view.Header || controller.Busy) return false;
            ActivateWorkspacePane(pane.PaneId);
            return ActivePane == view;
        }

        var detach = new MenuItem { Header = "Detach pane" };
        detach.Click += async (_, _) => { if (SelectSource()) await RemovePaneAsync(pane.PaneId); };
        var swap = new MenuItem { Header = "Swap with next pane" };
        swap.Click += (_, _) => { if (SelectSource()) SwapWithNext(pane.PaneId); };
        var move = new MenuItem { Header = "Move to new tab" };
        move.Click += async (_, _) => { if (SelectSource()) await MovePaneAsync(pane, false); };
        var moveWindow = new MenuItem { Header = "Move to new window" };
        moveWindow.Click += async (_, _) => { if (SelectSource()) await MovePaneAsync(pane, true); };
        var zoom = new MenuItem { Header = "Zoom / restore pane" };
        zoom.Click += async (_, _) =>
        {
            if (SelectSource() && ActiveLayout is { } layout) await TogglePaneZoomAsync(layout, pane.PaneId);
        };
        var equalize = new MenuItem { Header = "Equalize splits to 50/50" };
        equalize.Click += async (_, _) =>
        {
            if (SelectSource() && ActiveLayout is { } layout) await EqualizePaneSplitsAsync(layout, pane.PaneId);
        };
        var focus = new MenuItem { Header = "Focus pane" };
        foreach (var direction in Enum.GetValues<PaneDirection>())
        {
            var item = new MenuItem { Header = direction.ToString() };
            item.Click += async (_, _) =>
            {
                if (SelectSource() && ActiveLayout is { } layout) await FocusPaneDirectionAsync(layout, pane.PaneId, direction);
            };
            focus.Items.Add(item);
        }
        var ssh = new MenuItem { Header = "Split with SSH connection" };
        LinkHit? link = null;
        var openLink = new MenuItem { Header = "Open link" };
        openLink.Click += async (_, _) => { if (link is { } hit) await view.Terminal.OpenLinkAsync(hit); };
        var copyLink = new MenuItem { Header = "Copy link address" };
        copyLink.Click += async (_, _) => { if (link is { } hit) await view.Terminal.CopyLinkAsync(hit); };
        var menu = new ContextMenu { Items = { openLink, copyLink, focus, zoom, equalize, ssh, swap, move, moveWindow, detach } };
        // Before the menu shows: after that the pointer has left the terminal, which forgets the link.
        menu.Opening += (_, _) =>
        {
            link = view.Terminal.ContextLink;
            openLink.IsVisible = copyLink.IsVisible = link is not null;
        };
        menu.Opened += (_, _) =>
        {
            ssh.Items.Clear();
            foreach (var profile in connectionProfiles.Where(item => item.Protocol == ConnectionProtocol.Ssh))
            {
                var target = new MenuItem { Header = profile.Name };
                AddSplit("Split right", WorkspaceAxis.Horizontal);
                AddSplit("Split down", WorkspaceAxis.Vertical);
                ssh.Items.Add(target);
                void AddSplit(string label, WorkspaceAxis axis)
                {
                    var action = new MenuItem { Header = label };
                    action.Click += async (_, _) =>
                    {
                        if (SelectSource()) await ConnectProfileAsync(profile, axis, displayedTab, pane.PaneId);
                    };
                    target.Items.Add(action);
                }
            }
            ssh.IsEnabled = ssh.Items.Count > 0;
        };
        view.ContextMenu = menu;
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
                    controller.SetMessage(WorkspaceWindowLimit.Refusal(Workspace) ?? "The destination could not attach to the session.");
            }
        }
    }

    private bool RefuseAnotherWindow()
    {
        if (WorkspaceWindowLimit.Refusal(Workspace) is not { } refusal) return false;
        controller.SetMessage(refusal);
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
                    if (!closing) controller.SetMessage("The destination could not attach to the session.");
                    return;
                }
            }
            CopyPaneIdentity(target, pane.PaneId, session, view.FontSizeOverride);
            if (layouts.TryGetValue(source, out var original) && original.Panes.Count == 1)
                await TryCloseRestoredTabAsync(source, false);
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

    private async Task RemovePaneAsync(Guid id, Guid? source = null)
    {
        if ((source ?? displayedTab) is not Guid tab ||
            !paneState.TryRemove(tab, id, out var next, out var pane)) return;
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
    }

    private void ScheduleExitedPane(Guid screen, Guid pane, bool wasDisplayed)
    {
        var adjacent = tabs.AdjacentView(screen, 1)?.ViewId;
        // Disposal waits for the output reader. Let it finish reporting the exit first.
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            _ = UiCommand.RunAsync(CloseExitedAsync, "Close exited terminal"));

        async Task CloseExitedAsync()
        {
            if (closing) return;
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
