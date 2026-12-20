using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed class SettingsView : Border
{
    private readonly SolidColorBrush text;
    private readonly SolidColorBrush muted;
    private readonly SolidColorBrush accent;
    private readonly SolidColorBrush border;
    private readonly StackPanel root = new()
    {
        Name = "DesktopSettingsContent", Spacing = 10, Margin = new Thickness(18, 14),
        MaxWidth = 1000, HorizontalAlignment = HorizontalAlignment.Stretch
    };
    private readonly UniformGrid swatchGrid = new() { Columns = 8, Rows = 0, MaxWidth = 1112, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock notice = new() { Name = "SettingsNotice", TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly Button defaultTheme = new() { Name = "SettingsDefaultTheme" };
    private readonly TextBlock shellValue = new() { Name = "SettingsDefaultShellValue" };
    private readonly TextBlock domainValue = new() { Name = "SettingsAdmissionDomainValue" };
    private readonly TextBlock shortcutsValue = new() { Name = "SettingsShortcutsValue" };
    private readonly Dictionary<string, Button> swatches = [];
    private readonly List<(string Title, string SearchTerms, Border View)> sections = [];
    private readonly Dictionary<string, Button> categories = new(StringComparer.Ordinal);
    private readonly TextBox search = new() { Name = "SettingsSearch", Watermark = "Search settings" };
    private readonly TextBlock noMatches = new() { Text = "No matching settings.", IsVisible = false };
    private string? category;

    internal event Action<TerminalTheme>? ThemeSelected;
    internal event Action? MakeDefaultTheme;
    internal event Func<Task>? ChooseTheme;
    internal event Func<Task>? ChooseDefaultShell;
    internal event Func<Task>? ChooseAdmissionDomain;
    internal event Func<Task>? ChooseShortcuts;
    internal event Action<FooterItems, bool>? FooterChanged;
    internal event Action<int?>? TerminalFontChanged;
    private readonly Dictionary<int, Button> fontOptions = [];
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


    private Control TerminalFontOptions()
    {
        var choices = new WrapPanel { ItemSpacing = 6, LineSpacing = 4 };
        foreach (var size in DesktopPreferences.FontChoices.Append(TerminalMetrics.DefaultFontSize))
        {
            var reset = size == TerminalMetrics.DefaultFontSize;
            var button = new Button
            {
                Name = reset ? "ResetTerminalFont" : $"TerminalFont{size}",
                Content = reset ? $"Reset ({size} DIP)" : $"{size} DIP"
            };
            AutomationProperties.SetName(button, reset ? $"Reset terminal font to {size} DIP" : $"Terminal font {size} DIP");
            WorkspaceStyle.OutlineAction(button, text, border);
            button.Click += (_, _) => TerminalFontChanged?.Invoke(reset ? null : size);
            fontOptions.Add(size, button);
            choices.Children.Add(button);
        }
        return choices;
    }

    internal SettingsView(SolidColorBrush background, SolidColorBrush text,
        SolidColorBrush muted, SolidColorBrush accent, SolidColorBrush border)
    {
        this.text = text; this.muted = muted;
        this.accent = accent; this.border = border;
        Background = background;
        Name = "DesktopSettings";
        root.Children.Add(notice);
        foreach (var theme in TerminalTheme.All)
        {
            var button = CreateSwatch(theme);
            swatches.Add(theme.Name, button);
            swatchGrid.Children.Add(button);
        }
        var appearanceActions = new WrapPanel { Orientation = Orientation.Horizontal };
        var chooseTheme = Action("Choose theme…", "SettingsTheme", async () => await InvokeAsync(ChooseTheme));
        chooseTheme.Margin = new Thickness(0, 0, 6, 0);
        WorkspaceStyle.OutlineAction(defaultTheme, text, border);
        defaultTheme.Height = WorkspaceStyle.RowHeight;
        defaultTheme.Click += (_, _) => MakeDefaultTheme?.Invoke();
        appearanceActions.Children.Add(chooseTheme);
        appearanceActions.Children.Add(defaultTheme);
        AddSection("Appearance", "theme color " + string.Join(" ", swatches.Keys), swatchGrid, appearanceActions);
        AddSection("Terminal", "font size text default DIP footer folder git branch cpu usage peak memory",
            Label("Default terminal text size", text), TerminalFontOptions(),
            Label("Individual pane sizes take precedence.", muted), Label("Terminal footer", text), FooterOptions());
        AddSection("New sessions", "default shell profile admission domain",
            SettingRow("Default shell", shellValue, "SettingsDefaultShell", async () => await InvokeAsync(ChooseDefaultShell)),
            SettingRow("Admission domain", domainValue, "SettingsAdmissionDomain", async () => await InvokeAsync(ChooseAdmissionDomain)));
        AddSection("Keyboard", "commands palette shortcuts",
            SettingRow("Edit shortcuts", shortcutsValue, "SettingsShortcuts", async () => await InvokeAsync(ChooseShortcuts)));
        root.Children.Add(noMatches);
        noMatches.Foreground = muted;
        var choices = new WrapPanel { ItemSpacing = 4, LineSpacing = 4 };
        foreach (var title in sections.Select(section => section.Title).Prepend("All settings"))
        {
            var button = new Button { Content = title, HorizontalAlignment = HorizontalAlignment.Left };
            WorkspaceStyle.Compact(button);
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            button.Click += (_, _) =>
            {
                category = title == "All settings" ? null : title;
                search.Text = "";
                Filter();
            };
            categories.Add(title, button);
            choices.Children.Add(button);
        }
        search.TextChanged += (_, _) => Filter();
        AutomationProperties.SetName(search, "Search settings");
        var navigation = new StackPanel
        {
            Spacing = 8, Width = 172, Margin = new Thickness(18, 14, 0, 0),
            Children = { Header("Settings"), search, choices }
        };
        var scroll = new ScrollViewer
        {
            Name = "SettingsScroll",
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = root
        };
        var layout = new DockPanel { Children = { navigation, scroll } };
        DockPanel.SetDock(navigation, Dock.Left);
        SizeChanged += (_, e) =>
        {
            var compact = e.NewSize.Width < 680;
            DockPanel.SetDock(navigation, compact ? Dock.Top : Dock.Left);
            navigation.Width = compact ? double.NaN : 172;
            navigation.Margin = new Thickness(18, 14, compact ? 18 : 0, 0);
        };
        root.SizeChanged += (_, e) =>
            swatchGrid.Columns = e.NewSize.Width < 248 ? 1 : e.NewSize.Width < 496 ? 2 : e.NewSize.Width < 992 ? 4 : 8;
        Filter();
        Child = layout;
        AutomationProperties.SetName(this, "Desktop settings");
    }

    private void AddSection(string title, string searchTerms, params Control[] children)
    {
        var content = new StackPanel { Spacing = 10, Children = { Section(title) } };
        foreach (var child in children) content.Children.Add(child);
        var section = new Border
        {
            BorderBrush = border, BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(0, 0, 0, 14), Child = content
        };
        sections.Add((title, searchTerms, section));
        root.Children.Add(section);
    }

    private void Filter()
    {
        var query = (search.Text ?? "").Trim();
        var terms = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        foreach (var (title, searchTerms, view) in sections)
        {
            var index = title + " " + searchTerms + (title == "Keyboard" ? " " + rendered?.KeyboardIndex : "");
            view.IsVisible = terms.Length > 0
                ? terms.All(term => index.Contains(term, StringComparison.OrdinalIgnoreCase))
                : category is null || category == title;
        }
        noMatches.IsVisible = sections.All(section => !section.View.IsVisible);
        foreach (var (title, button) in categories)
            button.Foreground = terms.Length == 0 && title == (category ?? "All settings") ? accent : text;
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
            ColumnDefinitions = new ColumnDefinitions("*,Auto"), MinHeight = 38,
            HorizontalAlignment = HorizontalAlignment.Stretch, MaxWidth = 640
        };
        value.FontSize = WorkspaceStyle.FontSize;
        value.Foreground = muted;
        value.TextTrimming = TextTrimming.CharacterEllipsis;
        var description = new StackPanel
        {
            Spacing = 3, Margin = new Thickness(0, 0, 12, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Children = { Label(label, text), value }
        };
        button.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(description);
        Grid.SetColumn(button, 1);
        row.Children.Add(button);
        return row;
    }

    private Button Action(string content, string name, Func<Task?> action)
    {
        var button = WorkspaceButtonStyle.CreateOutline(content, text, border, name);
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
        foreach (var (size, button) in fontOptions)
        {
            var current = state.TerminalFontSize == size;
            button.BorderBrush = current ? accent : border;
            button.BorderThickness = new Thickness(current ? 2 : 1);
            AutomationProperties.SetHelpText(button, current ? "Current default" : "Set as the default terminal text size");
        }
        Filter();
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
