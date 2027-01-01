using AL.Workspaces;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace AL.Desktop;

internal sealed class DockController(
    SidePanels sides, WorkspaceToolHost tools, IActivePane active, INavigator navigator, IDialogs dialogs,
    WindowPhases phases, ILayoutSaver layout, Func<bool> windowVisible, Action<bool> setVisible, Action pageChanged)
{
    internal WorkspaceToolDock View { get; private set; } = null!;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(750) };
    internal int Width { get; set; } = WorkspaceDockSnapshot.DefaultWidth;
    internal bool Peek { get; set; }
    private bool widthChosen;
    internal bool DetailsVisible => sides.Dock.IsVisible && View?.Shows(DockToolIds.Details) == true;

    internal WorkspaceToolDock Build(FilesPalette colors, IDockTool[] tabs)
    {
        View = new WorkspaceToolDock(tabs, colors.Text, colors.Accent, colors.Selected, colors.Border);
        View.Changed += wasPinned =>
        {
            if (!widthChosen && View.Shown.FirstOrDefault(tool => tool.PreferredWidth is not null) is { } wide)
            {
                if (Width == WorkspaceDockSnapshot.DefaultWidth) Width = wide.PreferredWidth!.Value;
                widthChosen = true;
            }
            var collapse = wasPinned && !View.Pinned;
            if (collapse || View.Pinned) Peek = false;
            sides.Arrange();
            if (collapse) navigator.RestoreFocus();
            layout.Changed();
        };
        View.RevealRequested += page =>
        {
            ShowDock(page);
            View.FocusTab();
        };
        sides.Dock.PropertyChanged += (_, change) =>
        {
            if (change.Property != InputElement.IsKeyboardFocusWithinProperty) return;
            if (Peek && !sides.Dock.IsKeyboardFocusWithin)
                Dispatcher.UIThread.Post(() =>
                {
                    if (!phases.IsClosing && Peek && !sides.Dock.IsKeyboardFocusWithin &&
                        !View.MenuOpen && !dialogs.IsOpen) CollapseDock();
                });
        };
        View.Dismissed += () =>
        {
            setVisible(false);
            navigator.RestoreFocus();
        };
        View.WidthRequested += width =>
        {
            var next = Math.Clamp((int)Math.Round(width), WorkspaceDockSnapshot.MinimumWidth, WorkspaceDockSnapshot.MaximumWidth);
            if (next == Width) return;
            widthChosen = true;
            Width = next;
            sides.Arrange();
            layout.Changed();
        };
        timer.Tick += (_, _) => RefreshDock();
        return View;
    }

    internal void Stop() => timer.Stop();

    internal void ShowDock(string page)
    {
        if (phases.IsClosing || tools.IsVisible) return;
        View.ShowPage(page);
        setVisible(true);
    }

    private void CollapseDock()
    {
        Peek = false;
        sides.Arrange();
    }

    private void ReturnFromDock()
    {
        if (!View.Pinned) CollapseDock();
        else if (sides.Narrow) setVisible(false);
        active.Terminal.Focus();
    }

    internal void EscapeDock()
    {
        if (View.CurrentTool.CancelPending()) return;
        ReturnFromDock();
    }

    internal void SyncDock()
    {
        bool needsRefresh = !phases.IsClosing && windowVisible() &&
            !tools.IsVisible && sides.Dock.IsVisible && View.Shown.Any(tool => tool.NeedsRefresh);
        if (needsRefresh && !timer.IsEnabled) timer.Start();
        if (!needsRefresh) timer.Stop();
        if (needsRefresh) RefreshDock();
    }

    private void RefreshDock()
    {
        if (phases.IsClosing || phases.IsRestoringLayout || !sides.Dock.IsVisible || tools.IsVisible ||
            dialogs.IsOpen) return;
        foreach (var tool in View.Shown.Where(tool => tool.NeedsRefresh)) tool.Refresh();
    }

    internal WorkspaceDockSnapshot? CaptureDock()
    {
        if (View is null) return null;
        var dock = View.Capture(Width, sides.DockWanted);
        return View.IsDefault(dock) ? null : dock;
    }

    internal void RestoreDock(WorkspaceDockSnapshot saved)
    {
        Width = saved.Width;
        View.Restore(saved);
        widthChosen = Width != WorkspaceDockSnapshot.DefaultWidth ||
            View.CurrentTool.PreferredWidth is not null;
        pageChanged();
        Peek = false;
        sides.WantDock(saved.Visible);
        sides.Arrange();
    }

    internal void FocusRightDock()
    {
        if (tools.IsVisible) return;
        if (View.IsKeyboardFocusWithin) ReturnFromDock();
        else { setVisible(true); View.FocusTab(); }
    }
}
