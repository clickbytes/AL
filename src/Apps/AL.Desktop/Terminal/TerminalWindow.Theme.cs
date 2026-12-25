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
    private readonly ThemeSelection themeSelection = new();
    private DesktopPreferences appearancePreferences = DesktopPreferences.Default;
    private ResolvedAppearance? currentAppearance;
    private TerminalTheme committedTheme => themeSelection.Committed;
    private readonly SolidColorBrush ThemeSelected = new();
    private readonly SolidColorBrush ThemeBorder = new();
    private readonly SolidColorBrush ThemeBackground = new();
    private readonly SolidColorBrush ThemeAlert = new();
    private readonly SolidColorBrush ThemeWarning = new();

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
        Resources["TextControlBorderThemeThicknessFocused"] = new Thickness(0, 0, 0, 1);
        palette.SetColors(Surface, ThemeBorder, Text, Accent, ThemeSelected);
        alcPanel.SetColors(Surface, ThemeBorder, Text, Accent);
        alcPanel.Dismissed += () =>
        {
            RestoreAlcFocus();
            RefreshInputTarget();
        };
        LoadDesktopPreferences();
        FollowPreferences();
        ApplyTheme(committedTheme);
    }

    private void ApplyTheme(TerminalTheme theme)
    {
        var appearance = DesktopFontCatalog.Installed.Resolve(theme, appearancePreferences);
        if (currentAppearance?.UiFamily != appearance.UiFamily)
            FontFamily = new FontFamily(appearance.UiFamily);
        if (currentAppearance?.TerminalFamily != appearance.TerminalFamily)
        {
            var before = terminal.GridSize;
            terminal.SetFontFamily(appearance.TerminalFamily);
            previewTerminal.SetFontFamily(appearance.TerminalFamily);
            if (before != terminal.GridSize) QueueResize();
            foreach (var pane in panes.Values) pane.SetFontFamily(appearance.TerminalFamily);
        }
        currentAppearance = appearance;
        PopupChrome.Current = appearance;
        var colors = new ThemeColors(theme);
        palette.ApplyTheme(colors);
        connectionsView?.ApplyTheme(theme);
        palette.ApplyAppearance(appearance);
        alcPanel.ApplyAppearance(appearance);
        if (Content is AlDialogHost host)
        {
            host.ApplyTheme(theme);
            host.ApplyAppearance(appearance);
        }
        ThemeBackground.Color = Color.Parse(theme.Background);
        Background = ThemeBackground;
        Surface.Color = Color.Parse(theme.Surface);
        Text.Color = Color.Parse(theme.Text);
        Muted.Color = Color.Parse(appearance.Roles.Caption);
        Accent.Color = Color.Parse(theme.Accent);
        ThemeSelected.Color = Color.Parse(theme.Selected);
        ThemeBorder.Color = Color.Parse(theme.Border);
        primaryPaneFocus.Color = colors.Focus;
        ApplyWorkspaceTheme(theme, colors);
        ThemeAlert.Color = colors.Danger;
        ThemeWarning.Color = colors.Warning;
        WorkspaceButtonStyle.ApplyTheme(start, WorkspaceButtonVariant.Primary, colors, ThemeBorder.Color, ThemeAlert.Color);
        WorkspaceButtonStyle.ApplyTheme(resume, WorkspaceButtonVariant.Secondary, colors, ThemeBorder.Color, ThemeAlert.Color);
        WorkspaceButtonStyle.ApplyTheme(welcomeAgent.Button, WorkspaceButtonVariant.Secondary, colors, ThemeBorder.Color, ThemeAlert.Color);
        terminal.ColorTheme = previewTerminal.ColorTheme = theme;
        primaryPaneHeader.SetTheme(theme);
        primaryFooter.SetTheme(theme);
        foreach (var pane in panes.Values) pane.SetTheme(theme);
        foreach (var meter in sessionIndicators.Values.Concat(screenIndicators.Values))
            meter.ApplyAppearance(appearance);
        if (IsVisible) RefreshSessionTabs();
        UpdateScreenTabLabels();
    }

    /// <summary>Gives this window a theme of its own, or lets it follow Settings with null.</summary>
    private void CommitTheme(TerminalTheme? own)
    {
        var before = themeSelection.Own;
        themeSelection.Commit(own);
        if (terminal.ColorTheme != committedTheme) ApplyTheme(committedTheme);
        if (before != own) OwnThemeChanged();
    }

    // The saved session keeps the theme of its window.
    private void OwnThemeChanged()
    {
        MarkMainSnapshotDirty();
        RefreshSettingsView();
    }

    private async Task ChooseTheme()
    {
        if (closing || !HasThemeCapability || themeSelection.Previewing) return;
        var before = themeSelection.Own;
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
        choices.Items.Add(new ListBoxItem { Content = Label("Use the theme from Settings", 14, Text) });
        // The first row follows Settings; the rows after it are the themes.
        ThemeChoice? Chosen() => choices.SelectedIndex switch
        {
            < 0 => null,
            0 => new ThemeChoice(null),
            var index => new ThemeChoice(themes[index - 1])
        };
        foreach (var theme in themes)
        {
            var sample = new Border
            {
                Background = Brush.Parse(theme.Background),
                BorderBrush = Brush.Parse(theme.Border),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(0),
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
        choices.SelectedIndex = before is null ? 0 : Array.IndexOf(themes, before) + 1;
        choices.MaxHeight = Math.Max(100, Math.Min(280, Bounds.Height - 145));
        var cancel = ActionButton("Cancel");
        cancel.Name = "CancelTheme";
        var apply = ActionButton("Apply", WorkspaceButtonVariant.Primary);
        apply.Name = "ApplyTheme";
        apply.IsEnabled = choices.SelectedIndex >= 0;
        cancel.IsCancel = true;
        apply.IsDefault = true;
        var dialog = new Window
        {
            Title = "Theme for this window",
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
                    new ScrollEdgeShadows(choices),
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
            if (Chosen() is { } choice) ApplyTheme(choice.Own ?? themeSelection.Settings);
        };
        void FocusChoice()
        {
            if (choices.SelectedItem is ListBoxItem item) item.Focus();
            else choices.Focus();
        }
        cancel.Click += (_, _) => CloseAlDialog(dialog, false);
        apply.Click += (_, _) => CloseAlDialog(dialog, true);
        await themeSelection.PreviewAsync(async () =>
        {
            if (!await ShowAlDialogAsync<bool>(dialog, FocusChoice) || closing || !HasThemeCapability) return null;
            return Chosen();
        }, theme =>
        {
            if (!closing && theme != terminal.ColorTheme) ApplyTheme(theme);
        });
        if (!closing && themeSelection.Own != before) OwnThemeChanged();
    }
}
