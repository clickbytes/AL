using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;

namespace AL.Desktop;

internal class AlWindow : Window
{
    internal AlWindow()
    {
        ApplyWorkspaceTheme(TerminalTheme.Carbon, new ThemeColors(TerminalTheme.Carbon));
        SystemDecorations = SystemDecorations.BorderOnly;
        if (OperatingSystem.IsWindows())
        {
            // Paint through the native top inset while retaining the platform resize frame.
            ExtendClientAreaChromeHints = ExtendClientAreaChromeHints.NoChrome;
            ExtendClientAreaToDecorationsHint = true;
        }
    }

    protected void ApplyWorkspaceTheme(TerminalTheme theme, ThemeColors colors)
    {
        RequestedThemeVariant = theme.IsLight ? ThemeVariant.Light : ThemeVariant.Dark;
        PopupChrome.SetOutline(theme);
        colors.ApplyFields(Resources);
        Resources["ControlCornerRadius"] = new CornerRadius(0);
        Resources["OverlayCornerRadius"] = new CornerRadius(0);
        var selected = new SolidColorBrush(colors.Selected);
        var hover = new SolidColorBrush(colors.Hover);
        Resources["SystemControlHighlightListAccentLowBrush"] = selected;
        Resources["SystemControlHighlightListAccentMediumBrush"] = selected;
        Resources["SystemControlHighlightListAccentHighBrush"] = selected;
        Resources["SystemControlHighlightListLowBrush"] = hover;
        Resources["SystemControlHighlightListMediumBrush"] = hover;
    }

    internal Control WithTitleBar(Control content, IBrush surface, IBrush text, IBrush muted, IBrush border)
    {
        var title = new TextBlock
        {
            Text = Title, Foreground = text, FontSize = WorkspaceStyle.FontSize, Margin = new Thickness(12, 0),
            VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
            IsHitTestVisible = false
        };
        PropertyChanged += (_, e) =>
        {
            if (e.Property == TitleProperty) title.Text = Title;
        };
        var drag = CreateCaptionDragRegion();
        drag.Child = title;
        var buttons = BuildCaptionButtons(muted);
        DockPanel.SetDock(buttons, Dock.Right);
        var caption = new Border
        {
            Name = "AlWindowCaption", Height = WorkspaceStyle.TitleHeight,
            Background = surface, BorderBrush = border, BorderThickness = new Thickness(0, 0, 0, 1),
            Child = new DockPanel { Children = { buttons, drag } }
        };
        DockPanel.SetDock(caption, Dock.Top);
        return new DockPanel { Children = { caption, content } };
    }

    protected virtual void RequestClose() => Close();

    protected Border CreateCaptionDragRegion()
    {
        var drag = new Border { Background = Brushes.Transparent };
        drag.PointerPressed += (_, e) =>
        {
            if (WindowState == WindowState.FullScreen || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            if (e.ClickCount == 2) ToggleCaptionMaximize();
            else BeginMoveDrag(e);
            e.Handled = true;
        };
        return drag;
    }

    protected StackPanel BuildCaptionButtons(IBrush foreground)
    {
        var minimize = CaptionButton(WorkspaceIcon.Minimize, "MinimizeWindow", "Minimize window");
        var maximize = CaptionButton(WorkspaceIcon.Maximize, "MaximizeWindow", "Maximize window");
        var close = CaptionButton(WorkspaceIcon.Close, "CloseWindow", "Close window");
        minimize.Click += (_, _) => WindowState = WindowState.Minimized;
        maximize.Click += (_, _) => ToggleCaptionMaximize();
        close.Click += (_, _) => RequestClose();

        void Refresh()
        {
            bool maximized = WindowState == WindowState.Maximized;
            maximize.Content = WorkspaceStyle.Icon(maximized ? WorkspaceIcon.Restore : WorkspaceIcon.Maximize);
            Describe(maximize, maximized ? "Restore window" : "Maximize window");
            minimize.IsVisible = WindowState != WindowState.FullScreen;
            maximize.IsVisible = CanResize && minimize.IsVisible;
        }
        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty || e.Property == CanResizeProperty) Refresh();
        };
        Refresh();
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { minimize, maximize, close } };

        Button CaptionButton(WorkspaceIcon icon, string name, string label)
        {
            var button = new Button { Name = name, Content = WorkspaceStyle.Icon(icon), Foreground = foreground };
            WorkspaceStyle.Compact(button);
            button.Height = WorkspaceStyle.TitleHeight - 1;
            button.Width = 34;
            Describe(button, label);
            return button;
        }
    }

    private static void Describe(Button button, string label)
    {
        AutomationProperties.SetName(button, label);
        ToolTip.SetTip(button, label);
    }

    private void ToggleCaptionMaximize()
    {
        if (CanResize && WindowState != WindowState.FullScreen)
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }
}
