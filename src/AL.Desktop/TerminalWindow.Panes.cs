using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Avalonia.Input;
using Avalonia.Layout;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private readonly Dictionary<Guid, WorkspaceLayout> layouts = [];
    private readonly Dictionary<Guid, WorkspacePaneView> panes = [];
    private readonly PaneHeader primaryPaneHeader = new() { IsVisible = false };
    private IPointer? dragPointer;
    private readonly Border workspaceSurface = new();
    private Guid? displayedTab;
    private bool splitting;
    private WorkspaceLayout? ActiveLayout => displayedTab is Guid id ? layouts.GetValueOrDefault(id) : null;
    private WorkspacePaneView? ActivePane => ActiveLayout is { } layout ? panes.GetValueOrDefault(layout.ActivePaneId) : null;
    private SessionController ActiveController => ActivePane?.Controller ?? controller;
    private TerminalView ActiveTerminal => ActivePane?.Terminal ?? terminal;

    private readonly DockPanel primaryPaneContent = new();

    private Control BuildPrimaryPane()
    {
        DockPanel.SetDock(primaryPaneHeader, Dock.Top);
        primaryPaneContent.Children.Add(primaryPaneHeader);
        primaryPaneContent.Children.Add(BuildTerminalArea());
        BindHeader(primaryPaneHeader, () => PrimaryViewId);
        BindPaneDrag(primaryPaneHeader, () => PrimaryViewId, primaryPaneHeader.IsAction);
        return primaryPaneContent;
    }

    private void RefreshPrimaryPaneHeader()
    {
        primaryPaneHeader.IsVisible = PrimaryViewId is Guid primary && screenViews.ContainsKey(primary);
        primaryPaneHeader.DisplayName = PrimaryViewId is Guid id ? paneNames.GetValueOrDefault(id) : null;
        if (primaryPaneHeader.IsVisible)
            primaryPaneHeader.Update(controller, PrimaryViewId == ActiveLayout?.ActivePaneId);
    }

    private void BindHeader(PaneHeader header, Func<Guid?> getId)
    {
        bool ActivateTarget()
        {
            if (closing || splitting || controller.Busy || getId() is not Guid id)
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
            MarkMainSnapshotDirty();
            return;
        }
        if (controller.Current is not { } primary || !layout.TryClose(tab, out var remaining)) return;
        await controller.DetachAsync(primary.Id);
        if (!controller.Connected || controller.Current is not null || !layouts.ContainsKey(tab)) return;
        layouts[tab] = remaining;
        tabs.KeepLayoutWithoutPrimary(tab);
        restoredTabSelection = tab;
        activeViewRevision++;
        entries = null;
        Refresh();
        MarkMainSnapshotDirty();
        ActiveTerminal.Focus();
    }

    private void BindPaneDrag(Control header, Func<Guid?> getId, Func<Visual, bool>? exclude = null)
    {
        Point origin = default;
        header.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(header).Properties.IsLeftButtonPressed ||
                e.Source is Visual source && exclude?.Invoke(source) == true) return;
            if (getId() is Guid id)
            {
                ActivateWorkspacePane(id);
                ActiveTerminal.Focus();
            }
            origin = e.GetPosition(this);
            dragPointer = e.Pointer;
            e.Pointer.Capture(header);
        };
        header.PointerCaptureLost += (_, e) => { if (dragPointer == e.Pointer) dragPointer = null; };
        header.PointerReleased += (_, e) =>
        {
            if (dragPointer != e.Pointer) return;
            CancelPaneDrag();
            var position = e.GetPosition(this);
            if (Math.Abs(position.X - origin.X) + Math.Abs(position.Y - origin.Y) < 6 ||
                getId() is not Guid first || ActiveLayout is not { } layout) return;
            foreach (var leaf in layout.Panes)
            {
                var target = panes.GetValueOrDefault(leaf.PaneId)?.Header ?? primaryPaneHeader;
                if (leaf.PaneId == first || !target.IsEffectivelyVisible ||
                    !new Rect(target.Bounds.Size).Contains(e.GetPosition(target))) continue;
                if (layout.TrySwap(first, leaf.PaneId, out var changed)) ShowPaneLayout(changed);
                break;
            }
        };
    }

    private bool CancelPaneDrag()
    {
        if (dragPointer is not { } pointer) return false;
        dragPointer = null;
        pointer.Capture(null);
        return true;
    }

    private bool MovePaneFocus(KeyEventArgs e)
    {
        if (e.KeyModifiers != (KeyModifiers.Control | KeyModifiers.Alt) ||
            e.Key is not (Key.Left or Key.Right or Key.Up or Key.Down) || ActiveLayout is not { } layout)
            return false;
        var axis = e.Key is Key.Left or Key.Right ? WorkspaceAxis.Horizontal : WorkspaceAxis.Vertical;
        if (layout.Neighbor(layout.ActivePaneId, axis, e.Key is Key.Right or Key.Down) is not { } next) return false;
        ActivateWorkspacePane(next.PaneId);
        ActiveTerminal.Focus();
        return true;
    }

    private async Task SplitWorkspaceAsync(WorkspaceAxis axis)
    {
        if (splitting || closing || displayedTab is not Guid tab || ActiveLayout is not { } layout) return;
        var shell = defaultShell ?? WorkspaceTabs.Preferred(controller.Shells);
        if (layout.Panes.Count >= WorkspaceLayout.MaximumPanes || shell is null || !controller.Shells.Contains(shell))
        {
            controller.SetMessage("Choose an available shell and leave room for a new pane.");
            return;
        }
        splitting = true;
        WorkspacePaneView? staged = null;
        try
        {
            await using var creator = new SessionController();
            await creator.StartAsync();
            if (preferredDomain is { } domain) await creator.CreateInDomainAsync(shell, (80, 24), domain);
            else await creator.CreateAsync(shell, (80, 24));
            if (creator.Current is not { Exited: false } created)
            {
                controller.SetMessage(creator.Message);
                return;
            }
            await creator.DetachAsync();
            var leaf = new WorkspacePane(Guid.NewGuid(), created.Id);
            staged = new WorkspacePaneView(leaf, ActivateWorkspacePane, committedTheme);
            await staged.ConnectAsync();
            if (closing || displayedTab != tab || ActiveLayout is not { } current ||
                current.ActivePaneId != layout.ActivePaneId || staged.Controller.Current?.Id != created.Id ||
                !current.TrySplit(layout.ActivePaneId, leaf, Guid.NewGuid(), axis, 50, out var next))
            {
                controller.SetMessage("Could not split. The new session is available in Overview.");
                return;
            }
            var pane = staged;
            staged = null;
            pane.Controller.Changed += RefreshActivePane;
            panes.Add(leaf.PaneId, pane);
            ConfigurePaneMenu(leaf, pane);
            ShowPaneLayout(next);
            ActivateWorkspacePane(leaf.PaneId);
            await pane.Controller.TakeAsync();
            if (ActivePane == pane) pane.FocusTerminal();
        }
        finally
        {
            if (staged is not null) await staged.DisposeAsync();
            splitting = false;
        }
    }

    private void ConfigurePaneMenu(WorkspacePane pane, WorkspacePaneView view)
    {
        BindHeader(view.Header, () => pane.PaneId);
        BindPaneDrag(view.Header, () => pane.PaneId, view.IsHeaderAction);
        var detach = new MenuItem { Header = "Detach pane" };
        detach.Click += async (_, _) => await RemovePaneAsync(pane.PaneId);
        var swap = new MenuItem { Header = "Swap with next pane" };
        swap.Click += (_, _) => SwapWithNext(pane.PaneId);
        var move = new MenuItem { Header = "Move to new tab" };
        move.Click += async (_, _) => await MovePaneAsync(pane, false);
        var moveWindow = new MenuItem { Header = "Move to new window" };
        moveWindow.Click += async (_, _) => await MovePaneAsync(pane, true);
        view.ContextMenu = new ContextMenu { Items = { swap, move, moveWindow, detach } };
    }

    private void SwapWithNext(Guid id)
    {
        if (ActiveLayout is not { } layout) return;
        var target = layout.Panes.SkipWhile(item => item.PaneId != id).Skip(1).FirstOrDefault() ?? layout.Panes[0];
        if (layout.TrySwap(id, target.PaneId, out var changed)) ShowPaneLayout(changed);
    }

    private async Task MovePrimaryPaneAsync(bool newWindow)
    {
        if (splitting || controller.Busy || controller.Current is not { Exited: false } session ||
            displayedTab is not Guid tab || ActiveLayout is not { } layout || layout.ActivePaneId != tab ||
            (!newWindow && layout.Panes.Count == 1)) return;
        splitting = true;
        try
        {
            if (newWindow)
            {
                var target = new TerminalWindow(diagnostic: true, workspace: Workspace) { WindowState = WindowState.Maximized };
                target.Show();
                await target.controller.StartAsync();
                await target.controller.AttachAsync(session.Id, expectedGeneration: controller.Generation);
                if (target.closing || target.controller.Current?.Id != session.Id ||
                    displayedTab != tab || controller.Current?.Id != session.Id)
                {
                    if (!target.closing) target.Close();
                    return;
                }
                TransferPaneName(target, tab);
                await controller.DetachAsync(session.Id);
            }

            if (layouts.TryGetValue(tab, out var current) && current.TryClose(tab, out var remainder))
            {
                layouts[tab] = remainder;
                tabs.KeepLayoutWithoutPrimary(tab);
                if (newWindow) restoredTabSelection = tab;
            }
            else
            {
                tabs.RemoveView(tab);
                layouts.Remove(tab);
            }
            activeViewRevision++;
            entries = null;
            Refresh();
            MarkMainSnapshotDirty();
            ActiveTerminal.Focus();
        }
        finally { splitting = false; }
    }

    private async Task MovePaneAsync(WorkspacePane pane, bool newWindow)
    {
        if (splitting || displayedTab is not Guid source || pane.SessionId is not Guid session ||
            !panes.TryGetValue(pane.PaneId, out var view) || view.Controller.Current is not { Exited: false }) return;
        splitting = true;
        var target = newWindow ? new TerminalWindow(diagnostic: true, workspace: Workspace) : this;
        try
        {
            if (newWindow)
            {
                target.WindowState = WindowState.Maximized;
                target.Show();
                await target.controller.StartAsync();
            }
            if (!newWindow) ClearRestoredSelection();
            await target.controller.AttachAsync(session, keepTabs: true, expectedGeneration: view.Controller.Generation);
            if (target.closing || target.controller.Current?.Id != session)
            {
                controller.SetMessage("The destination could not attach to the session.");
                if (newWindow && !target.closing) target.Close();
                return;
            }
            TransferPaneName(target, pane.PaneId);
            if (layouts.TryGetValue(source, out var original) && original.Panes.Count == 1)
                await TryCloseRestoredTabAsync(source, false);
            else
                await RemovePaneAsync(pane.PaneId, source);
            MarkMainSnapshotDirty();
            target.ActiveTerminal.Focus();
        }
        finally { splitting = false; }
    }

    private void TransferPaneName(TerminalWindow target, Guid id)
    {
        if (target.PrimaryViewId is not Guid destination || !paneNames.TryGetValue(id, out var name)) return;
        target.paneNames[destination] = name;
        target.MarkMainSnapshotDirty();
        target.Refresh();
    }

    private async Task RemovePaneAsync(Guid id, Guid? source = null)
    {
        if ((source ?? displayedTab) is not Guid tab || !layouts.TryGetValue(tab, out var layout) || !layout.TryClose(id, out var next) || !panes.Remove(id, out var pane)) return;
        pane.Controller.Changed -= RefreshActivePane;
        activeViewRevision++;
        search.Dismiss(false);
        layouts[tab] = next;
        if (tab == displayedTab)
        {
            ShowPaneLayout(next);
            Refresh();
            ActiveTerminal.Focus();
        }
        await pane.DisposeAsync();
    }

    private async Task DisposeTabPanesAsync(Guid tab)
    {
        if (!layouts.Remove(tab, out var layout)) return;
        foreach (var leaf in layout.Panes)
            if (panes.Remove(leaf.PaneId, out var pane))
            {
                pane.Controller.Changed -= RefreshActivePane;
                await pane.DisposeAsync();
            }
    }

    private void RefreshActivePane()
    {
        if (!closing) Refresh();
    }
}
