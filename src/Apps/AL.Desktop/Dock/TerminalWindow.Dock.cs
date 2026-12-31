using AL.Workspaces;
using Avalonia.Controls;
using Avalonia.Threading;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private WorkspaceToolDock rightDock = null!;
    private readonly DispatcherTimer dockTimer = new() { Interval = TimeSpan.FromMilliseconds(750) };
    private int dockWidth = WorkspaceDockSnapshot.DefaultWidth;
    private bool DetailsVisible => inspectorDock.IsVisible && rightDock?.Current == WorkspaceDockView.Details;

    private WorkspaceToolDock BuildDock()
    {
        var colors = new FilesPalette(Text, Muted, Accent, ThemeBorder, Surface, ThemeBackground, ThemeSelected);
        rightDock = new WorkspaceToolDock(new Dictionary<WorkspaceDockView, Control>
        {
            [WorkspaceDockView.Details] = inspectorView,
            [WorkspaceDockView.Files] = BuildDockFiles(colors),
            [WorkspaceDockView.Problems] = BuildDockProblems(),
            [WorkspaceDockView.Sessions] = BuildDockSessions(),
            [WorkspaceDockView.Watch] = BuildDockWatch()
        }, Text, Accent, ThemeSelected, ThemeBorder);
        rightDock.Selected += ShowDock;
        inspectorDock.PropertyChanged += (_, change) =>
        {
            if (change.Property == IsKeyboardFocusWithinProperty) RefreshInputTarget();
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
            dockWidth = next;
            reflowSides();
            MarkMainSnapshotDirty();
        };
        dockTimer.Tick += (_, _) => RefreshDock();
        Closed += (_, _) => dockTimer.Stop();
        return rightDock;
    }

    private void ShowDock(WorkspaceDockView page)
    {
        if (closing || tools.IsVisible) return;
        bool changed = rightDock.Current != page;
        rightDock.ShowPage(page);
        SetInspector(true);
        if (rightDock.IsKeyboardFocusWithin) RefreshInputTarget();
        if (changed) MarkMainSnapshotDirty();
    }

    private void ReturnFromDock()
    {
        if (narrow) SetInspector(false);
        else ActiveTerminal.Focus();
    }

    private void SyncDock()
    {
        bool needsRefresh = !closing && IsVisible && WindowState != WindowState.Minimized &&
            !tools.IsVisible && inspectorDock.IsVisible && !DetailsVisible;
        if (needsRefresh && !dockTimer.IsEnabled) dockTimer.Start();
        if (!needsRefresh) dockTimer.Stop();
        if (needsRefresh) RefreshDock();
    }

    private void RefreshDock()
    {
        if (closing || restoringMainSnapshot || !inspectorDock.IsVisible || tools.IsVisible ||
            AlDialogHost.For(this).IsOpen) return;
        switch (rightDock.Current)
        {
            case WorkspaceDockView.Files: FollowDockFolder(); break;
            case WorkspaceDockView.Problems: RefreshDockProblems(); break;
            case WorkspaceDockView.Sessions: RefreshDockSessions(); break;
            case WorkspaceDockView.Watch: RefreshDockWatch(); break;
        }
    }

    private WorkspaceDockSnapshot? CaptureDock() => rightDock is null ||
        !chromeState.InspectorRequested && rightDock.Current == WorkspaceDockView.Details &&
        dockWidth == WorkspaceDockSnapshot.DefaultWidth ? null :
        new(rightDock.Current, dockWidth, chromeState.InspectorRequested);

    private void RestoreDock(WorkspaceDockSnapshot saved)
    {
        dockWidth = saved.Width;
        rightDock.ShowPage(saved.View);
        SetInspector(saved.Visible);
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
            yield return new($"Show {page} in right dock", "", () =>
            {
                ShowDock(page);
                return Task.CompletedTask;
            }, "sidebar inspector tools", PaletteCategory.Window, Id: "dock.show", Variant: page.ToString(),
                UnavailableReason: blocked);
        }
    }
}
