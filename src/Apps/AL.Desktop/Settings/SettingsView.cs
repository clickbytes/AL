using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed class SettingsView : Border
{
    private readonly SolidColorBrush background;
    private readonly SolidColorBrush text;
    private readonly SolidColorBrush muted;
    private readonly SolidColorBrush accent;
    private readonly SolidColorBrush border;
    private readonly StackPanel root = new()
    {
        Name = "DesktopSettingsContent", Spacing = 10, Margin = new Thickness(18, 14),
        MaxWidth = 1000, HorizontalAlignment = HorizontalAlignment.Center
    };
    private readonly UniformGrid swatchGrid = new() { Columns = 8, Rows = 0, MaxWidth = 1112, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock notice = new() { Name = "SettingsNotice", TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly Button defaultTheme = new() { Name = "SettingsDefaultTheme" };
    private readonly TextBlock shellValue = new() { Name = "SettingsDefaultShellValue" };
    private readonly TextBlock domainValue = new() { Name = "SettingsAdmissionDomainValue" };
    private readonly TextBlock shortcutsValue = new() { Name = "SettingsShortcutsValue" };
    private readonly Dictionary<string, Button> swatches = [];

    internal event Action<TerminalTheme>? ThemeSelected;
    internal event Action? MakeDefaultTheme;
    internal event Func<Task>? ChooseTheme;
    internal event Func<Task>? ChooseDefaultShell;
    internal event Func<Task>? ChooseAdmissionDomain;
    internal event Func<Task>? ChooseShortcuts;
    internal event Action<FooterItems, bool>? FooterChanged;
    private readonly Dictionary<FooterItems, CheckBox> footerOptions = [];

    internal void SetFooter(FooterItems hidden)
    {
        foreach (var (item, check) in footerOptions) check.IsChecked = !hidden.HasFlag(item);
    }

    private Control FooterOptions()
    {
        var row = new WrapPanel { ItemSpacing = 18, LineSpacing = 4 };
        foreach (var (item, label) in new[] { (FooterItems.Folder, "Folder"), (FooterItems.Git, "Git branch"),
            (FooterItems.Cpu, "CPU usage"), (FooterItems.Memory, "Peak memory") })
        {
            var check = new CheckBox { Content = label, Name = $"Footer{item}", Foreground = text, IsChecked = true };
            footerOptions.Add(item, check);
            check.Click += (_, _) => FooterChanged?.Invoke(item, check.IsChecked == true);
            row.Children.Add(check);
        }
        return row;
    }


    internal SettingsView(SolidColorBrush background, SolidColorBrush text,
        SolidColorBrush muted, SolidColorBrush accent, SolidColorBrush border)
    {
        this.background = background; this.text = text; this.muted = muted;
        this.accent = accent; this.border = border;
        Background = background;
        Name = "DesktopSettings";
        var title = Header("Settings");
        var description = Label("Theme, new sessions and keyboard shortcuts", muted);
        root.Children.Add(title);
        root.Children.Add(description);
        root.Children.Add(Section("Appearance"));
        foreach (var theme in TerminalTheme.All)
        {
            var button = CreateSwatch(theme);
            swatches.Add(theme.Name, button);
            swatchGrid.Children.Add(button);
        }
        root.Children.Add(swatchGrid);
        SizeChanged += (_, e) => swatchGrid.Columns = e.NewSize.Width < 560 ? 2 : e.NewSize.Width < 1000 ? 4 : 8;
        var appearanceActions = new WrapPanel { Orientation = Orientation.Horizontal };
        var chooseTheme = Action("Choose theme…", "SettingsTheme", async () => await InvokeAsync(ChooseTheme));
        chooseTheme.Margin = new Thickness(0, 0, 6, 0);
        WorkspaceStyle.OutlineAction(defaultTheme, text, border);
        defaultTheme.Height = WorkspaceStyle.RowHeight;
        defaultTheme.Click += (_, _) => MakeDefaultTheme?.Invoke();
        appearanceActions.Children.Add(chooseTheme);
        appearanceActions.Children.Add(defaultTheme);
        root.Children.Add(appearanceActions);
        root.Children.Add(notice);
        root.Children.Add(Section("Terminal footer"));
        root.Children.Add(FooterOptions());
        root.Children.Add(Section("New sessions"));
        root.Children.Add(SettingRow("Default shell", shellValue, "SettingsDefaultShell", async () => await InvokeAsync(ChooseDefaultShell)));
        root.Children.Add(SettingRow("Admission domain", domainValue, "SettingsAdmissionDomain", async () => await InvokeAsync(ChooseAdmissionDomain)));
        root.Children.Add(Section("Keyboard"));
        root.Children.Add(SettingRow("Commands / palette", shortcutsValue, "SettingsShortcuts", async () => await InvokeAsync(ChooseShortcuts)));
        Child = new ScrollViewer
        {
            Name = "SettingsScroll",
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            Content = root
        };
        AutomationProperties.SetName(this, "Desktop settings");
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
        ToolTip.SetTip(button, $"Apply {theme.Name} to this window");
        AutomationProperties.SetName(button, theme.Name + " theme for this window");
        button.Click += (_, _) => ThemeSelected?.Invoke(theme);
        return button;
    }

    private Control SettingRow(string label, TextBlock value, string buttonName, Func<Task?> action)
    {
        var button = Action(label + "…", buttonName, action);
        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("155,*,Auto"),
            HorizontalAlignment = HorizontalAlignment.Left, MinHeight = WorkspaceStyle.RowHeight
        };
        root.SizeChanged += (_, e) =>
        {
            row.Width = Math.Min(545, e.NewSize.Width);
            row.ColumnDefinitions[0].Width = new GridLength(e.NewSize.Width < 430 ? 100 : 155);
        };
        value.FontSize = WorkspaceStyle.FontSize;
        value.Margin = new Thickness(0, 0, 14, 0);
        value.TextTrimming = TextTrimming.CharacterEllipsis;
        value.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(Label(label, muted));
        Grid.SetColumn(value, 1); row.Children.Add(value);
        Grid.SetColumn(button, 2); row.Children.Add(button);
        return row;
    }

    private Button Action(string content, string name, Func<Task?> action)
    {
        var button = new Button { Name = name, Content = content };
        WorkspaceStyle.OutlineAction(button, text, border);
        button.Click += async (_, _) => await (action() ?? Task.CompletedTask);
        return button;
    }

    private static async Task InvokeAsync(Func<Task>? callback)
    {
        if (callback is not null) await callback();
    }

    private TextBlock Section(string title) => WorkspaceStyle.SectionHeading(title, accent);
    private TextBlock Header(string title) => new() { Text = title, Foreground = text, FontSize = WorkspaceStyle.FontSize + 2, FontWeight = FontWeight.SemiBold };
    private TextBlock Label(string value, IBrush color) => new() { Text = value, Foreground = color, FontSize = WorkspaceStyle.FontSize, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };

    private SettingsPresentation? rendered;

    internal void Render(SettingsPresentation state)
    {
        // Always restore checkbox state after a rejected click, even for an unchanged model.
        SetFooter(state.HiddenFooter);
        if (rendered == state) return;
        rendered = state;
        foreach (var (name, button) in swatches)
        {
            var active = name == state.Theme;
            button.BorderBrush = active ? accent : border;
            button.BorderThickness = active ? new Thickness(2) : new Thickness(1);
            AutomationProperties.SetHelpText(button, active ? "Current theme for this window" : "Select for this window only");
        }
        defaultTheme.Content = $"Use {state.Theme} for new windows";
        AutomationProperties.SetHelpText(defaultTheme, $"Saved default theme: {state.DefaultTheme}");
        shellValue.Text = state.Shell;
        domainValue.Text = state.Domain;
        shortcutsValue.Text = state.Shortcuts;
        notice.Text = state.Notice ?? "";
        notice.Foreground = state.Notice is null ? muted : accent;
        notice.IsVisible = state.Notice is not null;
    }
}
