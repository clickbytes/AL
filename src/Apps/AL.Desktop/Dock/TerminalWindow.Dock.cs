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
    private bool DetailsVisible => inspectorDock.IsVisible && rightDock?.Shows(WorkspaceDockView.Details) == true;

    private WorkspaceToolDock BuildDock()
    {
        var colors = new FilesPalette(Text, Muted, Accent, ThemeBorder, Surface, ThemeBackground, ThemeSelected);
        rightDock = new WorkspaceToolDock(new Dictionary<WorkspaceDockView, Control>
        {
            [WorkspaceDockView.Details] = inspectorView,
            [WorkspaceDockView.Files] = BuildDockFiles(colors),
            [WorkspaceDockView.Problems] = BuildDockProblems(),
            [WorkspaceDockView.Sessions] = BuildDockSessions(),
            [WorkspaceDockView.Watch] = BuildDockWatch(),
            [WorkspaceDockView.Assistant] = BuildDockAssistant()
        }, Text, Accent, ThemeSelected, ThemeBorder);
        rightDock.Changed += wasPinned =>
        {
            if (rightDock.Shows(WorkspaceDockView.Assistant) && !dockWidthChosen)
            {
                if (dockWidth == WorkspaceDockSnapshot.DefaultWidth) dockWidth = 380;
                dockWidthChosen = true;
            }
            var collapse = wasPinned && !rightDock.Pinned;
            if (collapse || rightDock.Pinned) dockPeek = false;
            reflowSides();
            if (collapse) RestoreWorkspaceFocus();
            RefreshInputTarget();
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
            RefreshInputTarget();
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

    private void ShowDock(WorkspaceDockView page)
    {
        if (closing || tools.IsVisible) return;
        rightDock.ShowPage(page);
        SetInspector(true);
        if (rightDock.IsKeyboardFocusWithin) RefreshInputTarget();
    }

    private void ShowAssistantDock() => ShowDock(WorkspaceDockView.Assistant);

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
        if (rightDock.Current == WorkspaceDockView.Assistant && assistant?.CancelPending() == true) return;
        ReturnFromDock();
    }

    private void SyncDock()
    {
        bool needsRefresh = !closing && IsVisible && WindowState != WindowState.Minimized &&
            !tools.IsVisible && inspectorDock.IsVisible &&
            (rightDock.Shows(WorkspaceDockView.Files) || rightDock.Shows(WorkspaceDockView.Problems) ||
             rightDock.Shows(WorkspaceDockView.Sessions) || rightDock.Shows(WorkspaceDockView.Watch));
        if (needsRefresh && !dockTimer.IsEnabled) dockTimer.Start();
        if (!needsRefresh) dockTimer.Stop();
        if (needsRefresh) RefreshDock();
    }

    private void RefreshDock()
    {
        if (closing || restoringMainSnapshot || !inspectorDock.IsVisible || tools.IsVisible ||
            AlDialogHost.For(this).IsOpen) return;
        if (rightDock.Shows(WorkspaceDockView.Files)) FollowDockFolder();
        if (rightDock.Shows(WorkspaceDockView.Problems)) RefreshDockProblems();
        if (rightDock.Shows(WorkspaceDockView.Sessions)) RefreshDockSessions();
        if (rightDock.Shows(WorkspaceDockView.Watch)) RefreshDockWatch();
    }

    private WorkspaceDockSnapshot? CaptureDock()
    {
        if (rightDock is null) return null;
        var dock = rightDock.Capture(dockWidth, chromeState.InspectorRequested);
        return DockLayout.IsDefault(dock) ? null : dock;
    }

    private void RestoreDock(WorkspaceDockSnapshot saved)
    {
        dockWidth = saved.Width;
        dockWidthChosen = dockWidth != WorkspaceDockSnapshot.DefaultWidth || saved.View == WorkspaceDockView.Assistant;
        rightDock.Restore(saved);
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
        foreach (var page in Enum.GetValues<WorkspaceDockView>())
        {
            yield return new($"Show {WorkspaceToolDock.Label(page)} in right dock", "", () =>
            {
                ShowDock(page);
                return Task.CompletedTask;
            }, "sidebar inspector tools", PaletteCategory.Window, Id: "dock.show", Variant: page.ToString(),
                UnavailableReason: blocked);
        }
    }
}
