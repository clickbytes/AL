using AL.Workspaces;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private WorkspaceToolDock rightDock = null!;
    private readonly DispatcherTimer dockTimer = new() { Interval = TimeSpan.FromMilliseconds(750) };
    private int dockWidth = WorkspaceDockSnapshot.DefaultWidth;
    private bool dockPeek, dockWidthChosen;
    private bool DetailsVisible => inspectorDock.IsVisible && rightDock?.Shows(DockToolIds.Details) == true;

    private WorkspaceToolDock BuildDock()
    {
        var colors = new FilesPalette(Text, Muted, Accent, ThemeBorder, Surface, ThemeBackground, ThemeSelected);
        rightDock = new WorkspaceToolDock(DockTools(colors), Text, Accent, ThemeSelected, ThemeBorder);
        rightDock.Changed += wasPinned =>
        {
            if (!dockWidthChosen && rightDock.Shown.FirstOrDefault(tool => tool.PreferredWidth is not null) is { } wide)
            {
                if (dockWidth == WorkspaceDockSnapshot.DefaultWidth) dockWidth = wide.PreferredWidth!.Value;
                dockWidthChosen = true;
            }
            var collapse = wasPinned && !rightDock.Pinned;
            if (collapse || rightDock.Pinned) dockPeek = false;
            reflowSides();
            if (collapse) RestoreWorkspaceFocus();
            MarkMainSnapshotDirty();
        };
        rightDock.RevealRequested += page =>
        {
            ShowDock(page);
            rightDock.FocusTab();
        };
        inspectorDock.PropertyChanged += (_, change) =>
        {
            if (change.Property != IsKeyboardFocusWithinProperty) return;
            if (dockPeek && !inspectorDock.IsKeyboardFocusWithin)
                Dispatcher.UIThread.Post(() =>
                {
                    if (!closing && dockPeek && !inspectorDock.IsKeyboardFocusWithin &&
                        !rightDock.MenuOpen && !AlDialogHost.For(this).IsOpen) CollapseDock();
                });
        };
        PropertyChanged += (_, change) =>
        {
            if (change.Property == IsVisibleProperty || change.Property == WindowStateProperty) SyncDock();
        };
        rightDock.Dismissed += () =>
        {
            SetInspector(false);
            RestoreWorkspaceFocus();
        };
        rightDock.WidthRequested += width =>
        {
            var next = Math.Clamp((int)Math.Round(width), WorkspaceDockSnapshot.MinimumWidth, WorkspaceDockSnapshot.MaximumWidth);
            if (next == dockWidth) return;
            dockWidthChosen = true;
            dockWidth = next;
            reflowSides();
            MarkMainSnapshotDirty();
        };
        dockTimer.Tick += (_, _) => RefreshDock();
        Closed += (_, _) => dockTimer.Stop();
        return rightDock;
    }

    // In the order of the tabs of a new window.
    private IDockTool[] DockTools(FilesPalette colors) =>
    [
        new DockTool(DockToolIds.Details, "Details", inspectorView, WorkspaceIcon.Information),
        new DockTool(DockToolIds.Files, "Files", BuildDockFiles(colors), WorkspaceIcon.FolderOpen, FollowDockFolder),
        new DockTool(DockToolIds.Problems, "Problems", BuildDockProblems(), WorkspaceIcon.Failure, RefreshDockProblems)
            { Place = DockPlace.Beside },
        new DockTool(DockToolIds.Sessions, "Sessions", BuildDockSessions(), WorkspaceIcon.Sessions, RefreshDockSessions),
        new DockTool(DockToolIds.Watch, "Watch", BuildDockWatch(), WorkspaceIcon.Eye, RefreshDockWatch),
        new DockTool(DockToolIds.Assistant, "AL", BuildDockAssistant())
            { PreferredWidth = 380, Place = DockPlace.Alone, Cancelling = () => assistant?.CancelPending() == true }
    ];

    private ScrollViewer BuildDockAssistant()
    {
        // A short split must scroll without measuring the sources list at infinite height.
        const double minimum = 480;
        assistantDockHost = new Border { Child = BuildAssistantPage(), Height = minimum };
        var viewport = new ScrollViewer
        {
            Name = "DockAssistantViewport", Content = assistantDockHost,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        viewport.SizeChanged += (_, e) => assistantDockHost.Height = Math.Max(minimum, e.NewSize.Height);
        return viewport;
    }

    private void ShowDock(string page)
    {
        if (closing || tools.IsVisible) return;
        rightDock.ShowPage(page);
        SetInspector(true);
    }

    private void ShowAssistantDock() => ShowDock(DockToolIds.Assistant);

    private void CollapseDock()
    {
        dockPeek = false;
        reflowSides();
    }

    private void ReturnFromDock()
    {
        if (!rightDock.Pinned) CollapseDock();
        else if (narrow) SetInspector(false);
        ActiveTerminal.Focus();
    }

    private void EscapeDock()
    {
        if (rightDock.CurrentTool.CancelPending()) return;
        ReturnFromDock();
    }

    private void SyncDock()
    {
        bool needsRefresh = !closing && IsVisible && WindowState != WindowState.Minimized &&
            !tools.IsVisible && inspectorDock.IsVisible && rightDock.Shown.Any(tool => tool.NeedsRefresh);
        if (needsRefresh && !dockTimer.IsEnabled) dockTimer.Start();
        if (!needsRefresh) dockTimer.Stop();
        if (needsRefresh) RefreshDock();
    }

    private void RefreshDock()
    {
        if (closing || Phases.IsRestoringLayout || !inspectorDock.IsVisible || tools.IsVisible ||
            AlDialogHost.For(this).IsOpen) return;
        foreach (var tool in rightDock.Shown.Where(tool => tool.NeedsRefresh)) tool.Refresh();
    }

    private WorkspaceDockSnapshot? CaptureDock()
    {
        if (rightDock is null) return null;
        var dock = rightDock.Capture(dockWidth, chromeState.InspectorRequested);
        return rightDock.IsDefault(dock) ? null : dock;
    }

    private void RestoreDock(WorkspaceDockSnapshot saved)
    {
        dockWidth = saved.Width;
        rightDock.Restore(saved);
        dockWidthChosen = dockWidth != WorkspaceDockSnapshot.DefaultWidth ||
            rightDock.CurrentTool.PreferredWidth is not null;
        surfaces.DockPageChanged();
        dockPeek = false;
        chromeState.RequestInspector(saved.Visible);
        reflowSides();
    }

    private IEnumerable<WorkspaceCommand> DockCommands()
    {
        var blocked = tools.IsVisible ? CommandAvailability.ReturnToTerminal : null;
        yield return new("Focus right dock", "", () =>
        {
            if (!tools.IsVisible)
            {
                if (rightDock.IsKeyboardFocusWithin) ReturnFromDock();
                else { SetInspector(true); rightDock.FocusTab(); }
            }
            return Task.CompletedTask;
        }, "sidebar details return terminal", PaletteCategory.Window, Id: WorkspaceActionIds.FocusDock,
            UnavailableReason: blocked);
        foreach (var tool in rightDock.Tools)
            yield return new($"Show {tool.Title} in right dock", "", () =>
            {
                ShowDock(tool.Id);
                return Task.CompletedTask;
            }, "sidebar inspector tools", PaletteCategory.Window, Id: "dock.show", Variant: tool.Name(),
                UnavailableReason: blocked);
    }
}
