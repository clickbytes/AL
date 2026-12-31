using AL.Workspaces;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

// The dock owns presentation and keyboard traversal. Each tool owns its own content and actions.
internal sealed class WorkspaceToolDock : Grid
{
    private readonly Dictionary<WorkspaceDockView, (Button Tab, Control Page)> pages = [];
    private readonly TextBlock title;
    private readonly Border grip;
    private readonly IBrush accent, text, selected;
    private Point? dragStart;
    private double dragWidth;
    internal WorkspaceDockView Current { get; private set; }
    internal event Action<WorkspaceDockView>? Selected;
    internal event Action<double>? WidthRequested;
    internal event Action? Dismissed;

    internal WorkspaceToolDock(IReadOnlyDictionary<WorkspaceDockView, Control> views, IBrush foreground,
        IBrush highlight, IBrush selection, IBrush border)
    {
        (text, accent, selected) = (foreground, highlight, selection);
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        var body = new Grid();
        foreach (var (kind, icon) in new[]
        {
            (WorkspaceDockView.Details, WorkspaceIcon.Information), (WorkspaceDockView.Files, WorkspaceIcon.FolderOpen),
            (WorkspaceDockView.Problems, WorkspaceIcon.Failure), (WorkspaceDockView.Sessions, WorkspaceIcon.Sessions),
            (WorkspaceDockView.Watch, WorkspaceIcon.Eye)
        })
        {
            var tab = IconButton("Dock" + kind, kind.ToString(), icon);
            tab.Click += (_, _) => Selected?.Invoke(kind);
            tab.KeyDown += (_, e) =>
            {
                if (e.KeyModifiers != KeyModifiers.None || e.Key is not (Key.Left or Key.Right)) return;
                e.Handled = true;
                var all = pages.Keys.ToArray();
                var next = all[(Array.IndexOf(all, kind) + (e.Key == Key.Right ? 1 : -1) + all.Length) % all.Length];
                Selected?.Invoke(next);
                FocusTab();
            };
            tabs.Children.Add(tab);
            body.Children.Add(views[kind]);
            pages.Add(kind, (tab, views[kind]));
        }

        var close = IconButton("DockClose", "Close right dock", WorkspaceIcon.Close);
        close.Click += (_, _) => Dismissed?.Invoke();
        DockPanel.SetDock(close, Dock.Right);
        var bar = new DockPanel { Children = { close, tabs } };
        title = WorkspaceStyle.Label("", text);
        title.FontWeight = FontWeight.SemiBold;
        title.Margin = new Thickness(4, 4, 0, 0);
        var header = new Border
        {
            BorderBrush = border, BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(4, 5, 5, 6), Child = new StackPanel { Children = { bar, title } }
        };
        DockPanel.SetDock(header, Dock.Top);
        grip = new Border
        {
            Name = "DockResize", Background = Brushes.Transparent, Width = 6,
            HorizontalAlignment = HorizontalAlignment.Left, Cursor = new Cursor(StandardCursorType.SizeWestEast)
        };
        ToolTip.SetTip(grip, "Drag to resize · Double-click to reset");
        grip.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(grip).Properties.IsLeftButtonPressed) return;
            e.Handled = true;
            if (e.ClickCount == 2) { WidthRequested?.Invoke(WorkspaceDockSnapshot.DefaultWidth); return; }
            dragStart = e.GetPosition(TopLevel.GetTopLevel(this));
            dragWidth = Bounds.Width;
            e.Pointer.Capture(grip);
        };
        grip.PointerMoved += (_, e) =>
        {
            if (dragStart is Point start && e.Pointer.Captured == grip)
                WidthRequested?.Invoke(dragWidth + start.X - e.GetPosition(TopLevel.GetTopLevel(this)).X);
        };
        grip.PointerReleased += (_, e) => { if (e.Pointer.Captured == grip) e.Pointer.Capture(null); };
        grip.PointerCaptureLost += (_, _) => dragStart = null;
        Children.Add(new DockPanel { Margin = new Thickness(5, 0, 0, 0), Children = { header, body } });
        Children.Add(grip);
        ShowPage(WorkspaceDockView.Details);
    }

    private Button IconButton(string name, string label, WorkspaceIcon icon)
    {
        var button = WorkspaceButtonStyle.Create(WorkspaceButtonSize.Compact);
        button.Name = name;
        button.Width = 31;
        button.Height = 28;
        button.Padding = default;
        button.Content = WorkspaceStyle.Icon(icon);
        button.Foreground = text;
        button.HorizontalContentAlignment = HorizontalAlignment.Center;
        AutomationProperties.SetName(button, label);
        ToolTip.SetTip(button, label);
        return button;
    }

    internal void FocusTab() => pages[Current].Tab.Focus();

    internal void ShowPage(WorkspaceDockView current)
    {
        Current = current;
        title.Text = current.ToString();
        foreach (var (kind, (tab, page)) in pages)
        {
            page.IsVisible = current == kind;
            tab.IsTabStop = current == kind;
            tab.Foreground = current == kind ? accent : text;
            tab.Background = current == kind ? selected : Brushes.Transparent;
            tab.BorderBrush = current == kind ? accent : Brushes.Transparent;
            tab.BorderThickness = new Thickness(0, 0, 0, 2);
        }
    }
}
