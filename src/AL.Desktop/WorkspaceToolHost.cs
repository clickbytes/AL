using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace AL.Desktop;

// Tool tabs do not own a shell, a controller or a snapshot entry.
internal sealed class WorkspaceToolHost : Border
{
    private readonly Dictionary<string, Control> pages = [];
    private readonly List<string> opened = [];
    private readonly StackPanel buttons = new() { Orientation = Orientation.Horizontal, Spacing = 1 };
    private readonly IBrush text;
    private readonly IBrush muted;
    private readonly IBrush accent;
    private readonly IBrush selected;
    internal string? Current { get; private set; }
    internal Control Buttons => buttons;
    internal IReadOnlyList<string> Opened => opened;
    internal event Action? Changed;
    internal event Action? FocusRequested;

    internal WorkspaceToolHost(IBrush background, IBrush text, IBrush muted, IBrush accent, IBrush selected)
    {
        Background = background;
        this.text = text;
        this.muted = muted;
        this.accent = accent;
        this.selected = selected;
        IsVisible = false;
        Focusable = true;
        Name = "WorkspaceToolHost";
    }

    internal void Register(string name, Control page) => pages.Add(name, page);

    internal void Open(string name)
    {
        if (Current == name)
        {
            Focus();
            return;
        }
        if (!opened.Contains(name)) opened.Add(name);
        Switch(name);
        Focus();
        buttons.Children[opened.IndexOf(name)].BringIntoView();
    }

    internal void ReturnToTerminal()
    {
        if (Current is not null) Switch(null);
    }

    internal void Close(string name)
    {
        var index = opened.IndexOf(name);
        if (index < 0) return;
        opened.RemoveAt(index);
        if (Current == name) Switch(null);
        else
        {
            var restoreFocus = buttons.Children[index].IsKeyboardFocusWithin;
            buttons.Children.RemoveAt(index);
            if (restoreFocus) FocusRequested?.Invoke();
        }
    }

    private void Switch(string? name)
    {
        Current = name;
        Child = name is null ? null : pages[name];
        IsVisible = name is not null;
        RenderTabs();
        Changed?.Invoke();
    }

    private void RenderTabs()
    {
        buttons.Children.Clear();
        foreach (var tool in opened)
        {
            var active = tool == Current;
            var tab = new Button { Content = tool, Foreground = active ? text : muted, Name = "ToolTab" + tool };
            WorkspaceStyle.Compact(tab);
            tab.Height = WorkspaceStyle.TitleHeight - 2;
            tab.Click += (_, _) => Open(tool);
            var close = new Button { Content = WorkspaceStyle.Icon(WorkspaceIcon.Close), Foreground = muted, Name = "CloseTool" + tool };
            WorkspaceStyle.Compact(close);
            close.Width = 22;
            close.Padding = new Thickness(0);
            AutomationProperties.SetName(close, "Close " + tool);
            ToolTip.SetTip(close, "Close " + tool);
            close.Click += (_, _) => Close(tool);
            buttons.Children.Add(new Border
            {
                BorderThickness = new Thickness(0, 1, 0, 0),
                BorderBrush = active ? accent : Brushes.Transparent,
                Background = active ? selected : Brushes.Transparent,
                Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { tab, close } }
            });
        }
    }
}
