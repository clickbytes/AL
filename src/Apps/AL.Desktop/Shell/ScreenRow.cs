using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>
/// Lays out the screen tabs of one window, followed by "+" and its options. The two buttons follow the
/// last tab and stay in view when the tabs scroll. The window decides what the buttons do and when.
/// </summary>
internal sealed class ScreenRow : Border
{
    internal const string NewScreenName = "New screen";
    private const string OptionsName = "New screen options";
    private const string OpeningName = "Opening screen…";

    private readonly Button add;
    private readonly Button options;
    private readonly Control plus = WorkspaceStyle.Icon(WorkspaceIcon.Plus);
    private readonly TextBlock busyMark;

    internal event Action? NewScreen;
    internal event Action<Control>? Options;

    internal ScreenRow(Control tabs, IBrush background, IBrush border, IBrush foreground, IBrush busy)
    {
        Name = "ScreenRow";
        Height = 26;
        Background = background;
        BorderBrush = border;
        BorderThickness = new Thickness(0, 0, 0, 1);
        busyMark = new TextBlock
        {
            Text = "…", FontSize = WorkspaceStyle.FontSize, Foreground = busy, IsVisible = false,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        };
        add = CreateButton("NewTerminalTab", NewScreenName, $"{NewScreenName} · Ctrl+Shift+T", 26, foreground);
        add.Content = new Grid { Width = WorkspaceStyle.IconSize, Height = WorkspaceStyle.IconSize, Children = { plus, busyMark } };
        options = CreateButton("NewTabOptions", OptionsName, OptionsName, 22, foreground);
        options.Content = WorkspaceStyle.Icon(WorkspaceIcon.ChevronDown);
        add.Click += (_, _) => NewScreen?.Invoke();
        options.Click += (_, _) => Options?.Invoke(options);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Children = { add, options } };
        DockPanel.SetDock(buttons, Dock.Right);
        var navigation = new ScrollViewer
        {
            Name = "ScreenNavigation",
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            Content = tabs
        };
        // Aligned left, the panel is as wide as its content, so the docked buttons follow the last tab.
        // The buttons are measured first, so tabs that do not fit scroll in the space that is left.
        Child = new DockPanel { HorizontalAlignment = HorizontalAlignment.Left, Children = { buttons, navigation } };
    }

    internal void ShowState(bool canStart, bool canChoose, bool opening)
    {
        add.IsEnabled = canStart && !opening;
        options.IsEnabled = canChoose;
        plus.IsVisible = !opening;
        busyMark.IsVisible = opening;
        AutomationProperties.SetName(add, opening ? OpeningName : NewScreenName);
    }

    private static Button CreateButton(string name, string label, string tip, double width, IBrush foreground)
    {
        var button = new Button
        {
            Name = name, Width = width, Foreground = foreground, CornerRadius = new CornerRadius(0),
            VerticalAlignment = VerticalAlignment.Center
        };
        WorkspaceStyle.Compact(button);
        button.Padding = new Thickness(0);
        AutomationProperties.SetName(button, label);
        ToolTip.SetTip(button, tip);
        return button;
    }
}
