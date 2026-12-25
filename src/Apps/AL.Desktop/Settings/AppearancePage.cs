using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>Theme, fonts, text size and shadows.</summary>
internal sealed class AppearancePage : SettingsPage
{
    private const string ThemeFont = "Theme default";
    private readonly UniformGrid swatchGrid = new()
    {
        Columns = 8, Rows = 0, MaxWidth = 1112, HorizontalAlignment = HorizontalAlignment.Left
    };
    private readonly Dictionary<string, Button> swatches = [];
    private readonly TextBlock ownThemeNote = new() { Name = "SettingsOwnTheme", TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel ownTheme = new() { Spacing = 6, IsVisible = false };
    private readonly ComboBox uiFamily = new SettingsComboBox { Name = "SettingsUiFamily", MinWidth = 210 };
    private readonly ComboBox terminalFamily = new SettingsComboBox { Name = "SettingsTerminalFamily", MinWidth = 210 };
    private readonly ComboBox effects = new SettingsComboBox { Name = "SettingsReducedEffects", MinWidth = 210 };
    private readonly Dictionary<int, Button> textSizes = [];
    private readonly Button themeFonts;

    internal event Action? FollowSettingsTheme;

    internal AppearancePage(SettingsBrushes brushes) : base("appearance", brushes)
    {
        foreach (var theme in TerminalTheme.All)
        {
            var button = CreateSwatch(theme);
            swatches.Add(theme.Name, button);
            swatchGrid.Children.Add(button);
        }
        SizeChanged += (_, e) =>
            swatchGrid.Columns = e.NewSize.Width < 248 ? 1 : e.NewSize.Width < 496 ? 2 : e.NewSize.Width < 992 ? 4 : 8;
        var followSettings = OutlineButton("Use the theme from Settings", "SettingsFollowTheme",
            () => FollowSettingsTheme?.Invoke());
        followSettings.HorizontalAlignment = HorizontalAlignment.Left;
        ownThemeNote.Foreground = brushes.Text;
        ownThemeNote.FontSize = WorkspaceStyle.FontSize;
        ownTheme.Children.Add(ownThemeNote);
        ownTheme.Children.Add(followSettings);
        AddSection("Theme", ownTheme, swatchGrid);

        ConfigureFamilies(uiFamily, "Interface font", DesktopFontCatalog.Installed.UiFamilies, "appearance.uiFont");
        ConfigureFamilies(terminalFamily, "Terminal font", DesktopFontCatalog.Installed.TerminalFamilies,
            "appearance.terminalFont");
        themeFonts = OutlineButton("Use the theme's fonts", "ResetAppearance", () => Edit("appearance.themeFonts", null));
        themeFonts.HorizontalAlignment = HorizontalAlignment.Left;
        AddSection("Text",
            Label("Interface font", brushes.Text), uiFamily,
            Label("Terminal font", brushes.Text), terminalFamily,
            Label("Terminal text size", brushes.Text), TextSizes(),
            Label("A pane you zoomed keeps its own size.", brushes.Muted),
            themeFonts);

        effects.ItemsSource = new[] { ThemeFont, "Off", "On" };
        AutomationProperties.SetName(effects, "Shadows and fades");
        effects.SelectionChanged += (_, _) => Edit("appearance.effects",
            effects.SelectedIndex switch { 1 => true, 2 => false, _ => null });
        AddSection("Effects",
            Label("Shadows and fades", brushes.Text), effects,
            Label("The Contrast theme always turns them off.", brushes.Muted));
    }

    protected override Control? Field(string fieldId) => fieldId switch
    {
        "appearance.theme" => swatches.Values.FirstOrDefault(),
        "appearance.uiFont" => uiFamily,
        "appearance.terminalFont" => terminalFamily,
        "appearance.themeFonts" => themeFonts,
        "appearance.effects" => effects,
        "terminal.textSize" => textSizes.Values.FirstOrDefault(),
        _ => null
    };

    protected override void Render(SettingsPresentation state, bool changed)
    {
        foreach (var (name, button) in swatches)
        {
            var active = name == state.SettingsTheme;
            Mark(button, active, Brushes.Accent, Brushes.Border);
            AutomationProperties.SetHelpText(button, active ? "Theme in Settings" : "Use in every window");
        }
        ownTheme.IsVisible = state.HasOwnTheme;
        ownThemeNote.Text = $"This window uses {state.Theme}. Settings uses {state.SettingsTheme}.";
        ShowFamily(uiFamily, state.UiFamily);
        ShowFamily(terminalFamily, state.TerminalFamily);
        effects.SelectedIndex = state.ReducedEffects switch { true => 1, false => 2, null => 0 };
        foreach (var (size, button) in textSizes)
        {
            var current = state.TerminalFontSize == size;
            Mark(button, current, Brushes.Accent, Brushes.Border);
            AutomationProperties.SetHelpText(button, current ? "Current default" : "Set as the default terminal text size");
        }
    }

    private void ConfigureFamilies(ComboBox list, string label, IEnumerable<string> families, string fieldId)
    {
        list.ItemsSource = new[] { ThemeFont }.Concat(families.OrderBy(x => x, StringComparer.OrdinalIgnoreCase)).ToArray();
        AutomationProperties.SetName(list, label);
        list.SelectionChanged += (_, _) => Edit(fieldId,
            list.SelectedItem as string is ThemeFont ? null : list.SelectedItem as string);
    }

    // A stored font that is not installed stays visible.
    private static void ShowFamily(ComboBox list, string? family)
    {
        if (family is not null && list.ItemsSource is IEnumerable<string> offered &&
            !offered.Contains(family, StringComparer.OrdinalIgnoreCase))
            list.ItemsSource = offered.Append(family).ToArray();
        list.SelectedItem = family ?? ThemeFont;
    }

    private Control TextSizes()
    {
        var choices = new WrapPanel { ItemSpacing = 6, LineSpacing = 4 };
        foreach (var size in DesktopPreferences.FontChoices.Append(TerminalMetrics.DefaultFontSize))
        {
            var isDefault = size == TerminalMetrics.DefaultFontSize;
            var button = OutlineButton(isDefault ? $"Default ({size})" : $"{size}",
                isDefault ? "ResetTerminalFont" : $"TerminalFont{size}",
                () => Edit("terminal.textSize", isDefault ? null : size));
            AutomationProperties.SetName(button, isDefault ? $"Default terminal text size, {size}" : $"Terminal text size {size}");
            textSizes.Add(size, button);
            choices.Children.Add(button);
        }
        return choices;
    }

    private Button CreateSwatch(TerminalTheme theme)
    {
        var sampleBackground = new SolidColorBrush(Color.Parse(theme.Background));
        var sampleSurface = new SolidColorBrush(Color.Parse(theme.Surface));
        var sampleText = new SolidColorBrush(Color.Parse(theme.Text));
        var sampleMuted = new SolidColorBrush(Color.Parse(theme.Muted));
        var sampleAccent = new SolidColorBrush(Color.Parse(theme.Accent));
        var sampleSelected = new SolidColorBrush(Color.Parse(theme.Selected));
        var sampleBorder = new SolidColorBrush(Color.Parse(theme.Border));
        var preview = new Border
        {
            Background = sampleBackground,
            BorderBrush = sampleBorder,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(5),
            Child = new StackPanel
            {
                Children =
                {
                    new Border { Background = sampleSelected, Height = 4, HorizontalAlignment = HorizontalAlignment.Left, Width = 36 },
                    new TextBlock { Text = "PS> dotnet build", Foreground = sampleAccent, FontSize = WorkspaceStyle.FontSize, Background = sampleSurface, TextTrimming = TextTrimming.CharacterEllipsis },
                    new TextBlock { Text = "Build succeeded", Foreground = sampleMuted, FontSize = WorkspaceStyle.FontSize }
                }
            }
        };
        var button = new Button
        {
            Name = "SettingsSwatch" + theme.Name,
            Content = new StackPanel { Spacing = 3, Children = { preview, Label(theme.Name, sampleText) } },
            Background = sampleBackground,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            MinWidth = 116,
            CornerRadius = new CornerRadius(0),
            Foreground = sampleText,
            BorderBrush = sampleBorder,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(4),
            Margin = new Thickness(2),
            MinHeight = 0,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch
        };
        WorkspaceButtonStyle.Mark(button, WorkspaceButtonVariant.Secondary);
        ToolTip.SetTip(button, $"Use {theme.Name}");
        AutomationProperties.SetName(button, theme.Name + " theme");
        button.Click += (_, _) => Edit("appearance.theme", theme);
        return button;
    }
}
