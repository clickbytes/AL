using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private readonly SolidColorBrush ThemeSelected = new();
    private readonly SolidColorBrush ThemeBorder = new();
    private readonly SolidColorBrush ThemeBackground = new();
    private readonly SolidColorBrush ThemeAlert = new();

    private void InitTheme()
    {
        Resources["SliderThumbBackground"] = Accent;
        Resources["SliderThumbBackgroundPointerOver"] = Text;
        Resources["SliderThumbBackgroundPressed"] = Accent;
        Resources["SliderThumbCornerRadius"] = new CornerRadius(0);
        Resources["SliderHorizontalThumbWidth"] = 6d;
        Resources["SliderHorizontalThumbHeight"] = 14d;
        Resources["SliderTrackFill"] = ThemeBorder;
        Resources["SliderTrackValueFill"] = ThemeBorder;
        Resources["TextControlBackgroundFocused"] = ThemeBackground;
        Resources["TextControlForegroundFocused"] = Text;
        Resources["TextControlBorderBrushFocused"] = Accent;
        Resources["TextControlPlaceholderForegroundFocused"] = Muted;
        Resources["TextControlPlaceholderForeground"] = Muted;
        Resources["TextControlBorderThemeThicknessFocused"] = new Thickness(0, 0, 0, 1);
        palette.SetColors(Surface, ThemeBorder, Text, Accent, ThemeSelected);
        alcPanel.SetColors(Surface, ThemeBorder, Text, Accent);
        alcPanel.Dismissed += () =>
        {
            RestoreAlcFocus();
            RefreshInputTarget();
        };
        LoadDesktopPreferences();
        ApplyTheme(committedTheme);
    }

    private void ApplyTheme(TerminalTheme theme)
    {
        ThemeBackground.Color = Color.Parse(theme.Background);
        Background = ThemeBackground;
        Surface.Color = Color.Parse(theme.Surface);
        Text.Color = Color.Parse(theme.Text);
        Muted.Color = Color.Parse(theme.Muted);
        Accent.Color = Color.Parse(theme.Accent);
        ThemeSelected.Color = Color.Parse(theme.Selected);
        ThemeBorder.Color = Color.Parse(theme.Border);
        var light = Surface.Color.R + Surface.Color.G + Surface.Color.B > 3 * 128;
        RequestedThemeVariant = light ? ThemeVariant.Light : ThemeVariant.Dark;
        ThemeAlert.Color = Color.Parse(light ? "#893A26" : "#FFB399");
        terminal.ColorTheme = previewTerminal.ColorTheme = theme;
        primaryPaneHeader.SetTheme(theme);
        foreach (var pane in panes.Values) pane.SetTheme(theme);
    }

    private void CommitTheme(TerminalTheme theme)
    {
        if (terminal.ColorTheme != theme) ApplyTheme(theme);
        committedTheme = theme;
    }

    private async Task ChooseTheme()
    {
        if (!HasThemeCapability || themePreviewActive) return;
        var original = committedTheme;
        var themes = TerminalTheme.All.ToArray();
        var choices = new ListBox
        {
            Name = "ThemeChoices",
            Background = Surface,
            Foreground = Text
        };
        var screen = Screens.ScreenFromWindow(this);
        if (screen is not null)
            choices.MaxHeight = Math.Max(90, screen.WorkingArea.Height / screen.Scaling - 120);
        AutomationProperties.SetName(choices, "Terminal themes");
        foreach (var theme in themes)
        {
            var sample = new Border
            {
                Background = Brush.Parse(theme.Background),
                BorderBrush = Brush.Parse(theme.Border),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(6, 2),
                Margin = new Thickness(12, 0, 0, 0),
                Child = Label("Aa", 13, Brush.Parse(theme.Accent), FontWeight.SemiBold)
            };
            DockPanel.SetDock(sample, Dock.Right);
            choices.Items.Add(new ListBoxItem
            {
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Content = new DockPanel
                {
                    Children = { sample, Label(theme.Name, 14, Text) }
                }
            });
        }
        choices.SelectedIndex = Array.IndexOf(themes, original);
        var cancel = ActionButton("Cancel");
        cancel.Name = "CancelTheme";
        var apply = ActionButton("Apply");
        apply.Name = "ApplyTheme";
        apply.IsEnabled = choices.SelectedIndex >= 0;
        var dialog = new Window
        {
            Title = "Terminal theme",
            Width = 350,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            RequestedThemeVariant = RequestedThemeVariant,
            Background = Surface,
            Content = new StackPanel
            {
                Margin = new Thickness(16), Spacing = 12,
                Children =
                {
                    choices,
                    new StackPanel
                    {
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Orientation = Orientation.Horizontal,
                        Spacing = 8,
                        Children = { cancel, apply }
                    }
                }
            }
        };
        choices.SelectionChanged += (_, _) =>
        {
            apply.IsEnabled = choices.SelectedIndex >= 0;
            if (choices.SelectedIndex < 0) return;
            ApplyTheme(themes[choices.SelectedIndex]);
            dialog.RequestedThemeVariant = RequestedThemeVariant;
        };
        dialog.Opened += (_, _) =>
        {
            if (choices.SelectedItem is ListBoxItem item) item.Focus();
            else choices.Focus();
        };
        cancel.Click += (_, _) => dialog.Close(false);
        apply.Click += (_, _) => dialog.Close(true);
        dialog.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                dialog.Close(false);
            }
            else if (e.Key == Key.Enter && apply.IsEnabled && e.Source is not Button)
            {
                e.Handled = true;
                dialog.Close(true);
            }
        }, RoutingStrategies.Tunnel);
        themePreviewActive = true;
        try
        {
            if (await dialog.ShowDialog<bool>(this)) CommitTheme(terminal.ColorTheme);
            else ApplyTheme(original);
        }
        finally { themePreviewActive = false; }
        ActiveTerminal.Focus();
    }
}
