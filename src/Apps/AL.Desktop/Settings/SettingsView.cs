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
    private readonly TextBlock customShellValue = new() { Name = "SettingsCustomShellValue" };
    private readonly StackPanel perUserGitBash = new() { Name = "PerUserGitBash", Spacing = 6, IsVisible = false };
    private string? perUserGitBashFile;
    private readonly CheckBox shellProfile = new() { Name = "LoadShellProfile", Content = "Load my shell startup files" };
    private readonly TextBlock domainValue = new() { Name = "SettingsAdmissionDomainValue" };
    private readonly TextBlock shortcutsValue = new() { Name = "SettingsShortcutsValue" };
    private readonly StartupChoiceView startupChoice;
    private readonly Dictionary<string, Button> swatches = [];
    private readonly List<(string Title, string SearchTerms, Border View)> sections = [];
    private readonly Dictionary<string, Button> categories = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Control> fieldControls = new(StringComparer.Ordinal);
    private SettingsSearchBox settingsSearch = null!;
    private readonly ComboBox compactNavigation = new() { Name = "SettingsCategorySelector", IsVisible = false };
    private readonly StackPanel shortcutRows = new() { Spacing = 3 };
    private readonly TextBox shortcutFilter = new() { Name = "KeyboardCatalogFilter", Watermark = "Find an action, shortcut or scope" };
    private readonly Dictionary<string, Button> appearanceButtons = [];
    private Button? previewToggle;
    private bool expandedPreview;
    private bool syncingCategory;
    private string? category;
    private SettingsTarget selectedTarget = new("themes");
    private StackPanel? appearanceTabs;
    private SettingsLayout? settingsLayout;
    private StackPanel? categoryChoices;
    private ScrollViewer? previewScrollHost;
    private readonly AgentAccountsView agentAccounts;

    internal AgentAccountsView AgentAccounts => agentAccounts;
    internal event Action? AgentProfilesChanged;

    internal event Action<SettingsTarget, object?>? FieldEdited;
    internal event Func<bool>? ApplyRequested;
    internal event Action? DiscardRequested;
    internal bool HasPendingChanges => rendered?.IsDirty == true;

    internal void NavigateTo(SettingsTarget target)
    {
        if (!SettingsNavigation.TryGetTitle(target.PageId, out var title)) return;
        selectedTarget = target;
        category = title;
        syncingCategory = true;
        compactNavigation.SelectedIndex = target.PageId switch
        {
            "themes" or "typography" or "effects" => 0, "terminal" => 1, "sessions" => 2, "agents" => 4, _ => 3
        };
        syncingCategory = false;
        terminalPreviewComponent.ShowEffectsSample(target.PageId == "effects");
        ArrangeLayout(Bounds.Width);
        Filter();
        startupChoice.Reload();
        if (target.PageId == "agents" && TopLevel.GetTopLevel(agentAccounts) is not null) agentAccounts.Reload();
        if (target.FieldId is not null)
        {
            var control = FindField(target.FieldId);
            if (control is not null)
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    if (selectedTarget != target || !control.IsEffectivelyVisible) return;
                    control.BringIntoView();
                    control.Focus();
                }, Avalonia.Threading.DispatcherPriority.Loaded);
        }
    }

    // Escape reaches Settings through this: the search first, then an open account form.
    internal bool TryClearSearch()
    {
        return settingsSearch.TryClear() || (category is null or "Agent accounts") && agentAccounts.TryCancelEdit();
    }

    internal bool ApplyPendingChanges() => ApplyRequested?.Invoke() == true;

    internal void DiscardPendingChanges()
    {
        DiscardRequested?.Invoke();
        if (rendered is not null) ResetDraft(rendered);
        terminalPreviewComponent.Refresh();
    }

    private Control? FindField(string fieldId) => fieldId switch
    {
        "appearance.theme" => swatches.Values.FirstOrDefault(),
        "appearance.defaultTheme" => defaultTheme,
        "appearance.uiFont" => uiFamily,
        "appearance.terminalFont" => terminalFamily,
        "appearance.effects" => reducedEffects,
        "terminal.textSize" => fontOptions.Values.FirstOrDefault(),
        "terminal.footer.folder" => footerOptions.GetValueOrDefault(FooterItems.Folder),
        "terminal.footer.gitBranch" => footerOptions.GetValueOrDefault(FooterItems.Git),
        "terminal.footer.cpu" => footerOptions.GetValueOrDefault(FooterItems.Cpu),
        "terminal.footer.memory" => footerOptions.GetValueOrDefault(FooterItems.Memory),
        "terminal.footer.graphs" => resourceGraphs,
        "terminal.header.resources" => resourceHeader,
        "terminal.agentAttention" => agentFlash,
        "sessions.startup" => startupChoice.Selected,
        "sessions.shell" => fieldControls.GetValueOrDefault("SettingsDefaultShell"),
        "sessions.shellProfile" => shellProfile,
        "sessions.customShell" => fieldControls.GetValueOrDefault("SettingsCustomShell"),
        "sessions.cpuLimit" => cpuPercent,
        "sessions.domain" => fieldControls.GetValueOrDefault("SettingsAdmissionDomain"),
        "keyboard.shortcuts" => fieldControls.GetValueOrDefault("SettingsShortcuts"),
        "keyboard.ctrlWheelZoom" => ctrlWheelZoom,
        "agents.accounts" => agentAccounts.FirstAction,
        _ => null
    };

    internal event Func<Task>? ChooseDefaultShell;
    internal event Func<Task>? ChooseCustomShell;
    internal event Func<Task>? ChooseAdmissionDomain;
    internal event Func<string, Task>? UseAsCustomShell;
    internal event Func<Task>? ChooseShortcuts;
    private bool rendering;
    private Button? applyButton;
    private Button? discardButton;
    private TextBlock? pendingNotice;
    private readonly SettingsTerminalPreview terminalPreviewComponent = new();
    private readonly ComboBox uiFamily = new() { Name = "SettingsUiFamily", MinWidth = 210 };
    private readonly ComboBox terminalFamily = new() { Name = "SettingsTerminalFamily", MinWidth = 210 };
    private readonly ComboBox reducedEffects = new() { Name = "SettingsReducedEffects", MinWidth = 210 };
    private readonly Dictionary<int, Button> fontOptions = [];
    private readonly Dictionary<FooterItems, CheckBox> footerOptions = [];
    private readonly CheckBox resourceGraphs = new() { Content = "Show footer resource graphs", Name = "ShowResourceGraphs" };
    private readonly TextBlock footerResourceHint = new() { Text = "Set Resources in header to Off to use the footer controls." };
    private readonly ComboBox resourceHeader = new()
    {
        Name = "ResourceHeaderMode", ItemsSource = new[] { "Off", "Values", "Values and charts" }
    };
    private CheckBox ctrlWheelZoom = null!;
    private readonly CheckBox agentFlash = new()
    {
        Content = "Flash the taskbar when an agent needs attention", Name = "FlashOnAgentAttention"
    };
    private const decimal BasisPointsPerPercent = 100m;
    private readonly NumericUpDown cpuPercent = new()
    {
        Name = "DefaultTerminalCpuPercent", Minimum = 1m / BasisPointsPerPercent,
        Maximum = AL.Session.Contracts.TerminalResourceSnapshot.CpuPolicyMaxBasisPoints / BasisPointsPerPercent,
        Increment = 0.01m, FormatString = "0.00", Width = 130,
        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left
    };

    internal void SetFooter(FooterItems hidden)
    {
        foreach (var (item, check) in footerOptions) check.IsChecked = !hidden.HasFlag(item);
    }

    private Control FooterOptions()
    {
        var row = new WrapPanel { ItemSpacing = 18, LineSpacing = 4 };
        foreach (var (item, label) in new[] { (FooterItems.Folder, "Folder"), (FooterItems.Git, "Git branch"),
            (FooterItems.Cpu, "CPU usage"), (FooterItems.Memory, "Memory usage") })
        {
            var check = new CheckBox { Content = label, Name = $"Footer{item}", Foreground = text, IsChecked = true };
            footerOptions.Add(item, check);
            check.Click += (_, _) => FieldEdited?.Invoke(new SettingsTarget("terminal", item switch
            {
                FooterItems.Folder => "terminal.footer.folder", FooterItems.Git => "terminal.footer.gitBranch",
                FooterItems.Cpu => "terminal.footer.cpu", _ => "terminal.footer.memory"
            }), check.IsChecked == true);
            row.Children.Add(check);
        }
        resourceGraphs.Foreground = text;
        resourceGraphs.Click += (_, _) => FieldEdited?.Invoke(new SettingsTarget("terminal", "terminal.footer.graphs"),
            resourceGraphs.IsChecked == true);
        row.Children.Add(resourceGraphs);
        AutomationProperties.SetName(resourceHeader, "Resources in header");
        resourceHeader.SelectionChanged += (_, _) =>
        {
            if (!rendering && resourceHeader.SelectedIndex >= 0)
                FieldEdited?.Invoke(new SettingsTarget("terminal", "terminal.header.resources"),
                    (ResourceHeaderMode)resourceHeader.SelectedIndex);
        };
        row.Children.Add(Label("Resources in header", text));
        row.Children.Add(resourceHeader);
        footerResourceHint.Foreground = muted;
        footerResourceHint.FontSize = WorkspaceStyle.FontSize;
        footerResourceHint.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(footerResourceHint);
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
            if (reset) WorkspaceButtonStyle.SetIcon(button, WorkspaceIcon.Reset);
            button.Click += (_, _) => FieldEdited?.Invoke(new SettingsTarget("typography", "terminal.textSize"), reset ? null : size);
            fontOptions.Add(size, button);
            choices.Children.Add(button);
        }
        return choices;
    }

    internal SettingsView(SolidColorBrush background, SolidColorBrush text,
        SolidColorBrush muted, SolidColorBrush accent, SolidColorBrush border,
        Func<bool> reopensLastSession, Action<bool> saveReopensLastSession,
        Action<string> reportStartupFailure)
    {
        this.text = text; this.muted = muted;
        this.accent = accent; this.border = border;
        settingsSearch = new SettingsSearchBox(target => NavigateTo(target), background, text, muted, accent, border);
        settingsSearch.QueryChanged += Filter;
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
        WorkspaceStyle.OutlineAction(defaultTheme, text, border);
        defaultTheme.Height = WorkspaceStyle.RowHeight;
        defaultTheme.Click += (_, _) => FieldEdited?.Invoke(new SettingsTarget("themes", "appearance.defaultTheme"),
            rendered is not null && rendered.DefaultTheme != rendered.WindowTheme);
        appearanceActions.Children.Add(defaultTheme);
        AddSection("Appearance", "theme color " + string.Join(" ", swatches.Keys), swatchGrid, appearanceActions);
        ConfigureFamilyChoices(uiFamily, DesktopFontCatalog.Installed.UiFamilies);
        ConfigureFamilyChoices(terminalFamily, DesktopFontCatalog.Installed.TerminalFamilies);
        reducedEffects.ItemsSource = new[] { "Theme default", "Reduced", "Full" };
        AutomationProperties.SetName(reducedEffects, "Visual effects");
        uiFamily.SelectionChanged += (_, _) =>
        {
            UpdatePreviewFont();
            if (!rendering) FieldEdited?.Invoke(new SettingsTarget("typography", "appearance.uiFont"), SelectedFamily(uiFamily));
        };
        terminalFamily.SelectionChanged += (_, _) =>
        {
            UpdatePreviewFont();
            if (!rendering) FieldEdited?.Invoke(new SettingsTarget("typography", "appearance.terminalFont"), SelectedFamily(terminalFamily));
        };
        reducedEffects.SelectionChanged += (_, _) =>
        {
            UpdatePreviewFont();
            if (!rendering) FieldEdited?.Invoke(new SettingsTarget("effects", "appearance.effects"),
                reducedEffects.SelectedIndex switch { 1 => true, 2 => false, _ => null });
        };
        var themeDefaults = Action("Use theme defaults", "ResetAppearance", () =>
        {
            uiFamily.SelectedItem = "Theme default";
            terminalFamily.SelectedItem = "Theme default";
            reducedEffects.SelectedIndex = 0;
            UpdatePreviewFont();
            return Task.CompletedTask;
        });
        AddSection("Typography", "interface terminal font family terminal text size font default DIP",
            Label("Interface font family", text), uiFamily,
            Label("Terminal font family", text), terminalFamily,
            Label("Default terminal text size", text), TerminalFontOptions(),
            Label("Individual pane sizes take precedence.", muted),
            new WrapPanel { ItemSpacing = 6, Children = { themeDefaults } });
        AddSection("Effects", "visual effects reduced contrast",
            Label("Visual effects", text), reducedEffects, Label("Contrast always uses reduced effects.", muted));
        agentFlash.Foreground = text;
        agentFlash.Click += (_, _) => FieldEdited?.Invoke(new SettingsTarget("terminal", "terminal.agentAttention"),
            agentFlash.IsChecked == true);
        AddSection("Terminal", "footer folder git branch cpu usage peak memory agent attention flash taskbar",
            Label("Terminal footer", text), FooterOptions(), agentFlash);
        AutomationProperties.SetName(cpuPercent, "Default terminal CPU limit, percent of host");
        cpuPercent.ValueChanged += (_, e) =>
        {
            if (!rendering && e.NewValue is decimal percent)
                FieldEdited?.Invoke(new SettingsTarget("sessions", "sessions.cpuLimit"),
                    decimal.ToInt32(decimal.Round(percent * BasisPointsPerPercent)));
        };
        shellProfile.Foreground = text;
        shellProfile.Click += (_, _) => FieldEdited?.Invoke(new SettingsTarget("sessions", "sessions.shellProfile"),
            shellProfile.IsChecked == true);
        perUserGitBash.Children.Add(Label(
            "Git Bash is installed for your account only, so AL does not list it. You can add it as your custom shell.",
            muted));
        var useGitBash = Action("Use as custom shell…", "SettingsUsePerUserGitBash",
            () => perUserGitBashFile is { } file ? UseAsCustomShell?.Invoke(file) : null);
        useGitBash.HorizontalAlignment = HorizontalAlignment.Left;
        perUserGitBash.Children.Add(useGitBash);
        startupChoice = new StartupChoiceView(text, reopensLastSession, saveReopensLastSession,
            reportStartupFailure);
        AddPageSection("New sessions", "When AL starts", "startup start reopen last session home", startupChoice);
        AddSection("New sessions", "default shell profile startup files custom admission domain CPU limit resources",
            Label("Default terminal CPU limit (% of host)", text), cpuPercent,
            SettingRow("Default shell", shellValue, "SettingsDefaultShell", async () => await InvokeAsync(ChooseDefaultShell)),
            shellProfile,
            Label("New shells run your own profile or startup scripts, so their prompt and behaviour can differ. WSL always runs its own. Shells with an agent account never do.", muted),
            SettingRow("Custom shell", customShellValue, "SettingsCustomShell", async () => await InvokeAsync(ChooseCustomShell)),
            perUserGitBash,
            SettingRow("Admission domain", domainValue, "SettingsAdmissionDomain", async () => await InvokeAsync(ChooseAdmissionDomain)));
        ctrlWheelZoom = new CheckBox { Content = "Zoom terminal text with Ctrl+wheel", Name = "CtrlWheelZoom", Foreground = text };
        ctrlWheelZoom.Click += (_, _) => FieldEdited?.Invoke(new SettingsTarget("keyboard", "keyboard.ctrlWheelZoom"), ctrlWheelZoom.IsChecked == true);
        shortcutFilter.TextChanged += (_, _) => RenderShortcutRows();
        AutomationProperties.SetName(shortcutFilter, "Filter keyboard shortcuts");
        AddSection("Keyboard", "commands palette shortcuts zoom text Ctrl wheel",
            SettingRow("Edit shortcuts", shortcutsValue, "SettingsShortcuts", async () => await InvokeAsync(ChooseShortcuts), WorkspaceIcon.Keyboard),
            ctrlWheelZoom, shortcutFilter, shortcutRows);
        agentAccounts = new AgentAccountsView(new AgentAccountsPresenter(AgentAccountStore.Default()),
            text, muted, accent, border);
        agentAccounts.ProfilesChanged += () => AgentProfilesChanged?.Invoke();
        AddSection("Agent accounts", "agent account claude codex profile folder sign in", agentAccounts);
        var choices = new StackPanel { Spacing = 4 };
        categoryChoices = choices;
        var routes = SettingsNavigation.Pages;
        compactNavigation.ItemsSource = routes.Select(route => route.Label).ToArray();
        AutomationProperties.SetName(compactNavigation, "Settings category");
        compactNavigation.SelectionChanged += (_, _) =>
        {
            var index = compactNavigation.SelectedIndex;
            if (!syncingCategory && index >= 0 && index < routes.Count) NavigateTo(new SettingsTarget(routes[index].PageId));
        };
        foreach (var route in routes)
        {
            var title = route.Label;
            var pageId = route.PageId;
            var icon = route.Icon;
            var button = WorkspaceButtonStyle.CreateOutline(title, text, border, "SettingsPage" + pageId);
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            WorkspaceButtonStyle.SetIcon(button, icon);
            button.Click += (_, _) =>
            {
                var target = new SettingsTarget(pageId);
                NavigateTo(target);
            };
            categories.Add(pageId, button);
            choices.Children.Add(button);
        }
        compactNavigation.SelectedIndex = 0;
        appearanceTabs = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Name = "SettingsAppearanceTabs" };
        foreach (var (title, id) in new[] { ("Themes", "themes"), ("Typography", "typography"), ("Effects", "effects") })
        {
            var tab = Action(title, "SettingsAppearance" + title, () => { NavigateTo(new SettingsTarget(id)); return Task.CompletedTask; });
            appearanceButtons.Add(id, tab);
            appearanceTabs.Children.Add(tab);
        }
        root.Children.Insert(0, appearanceTabs);
        var navigation = new StackPanel
        {
            Spacing = 8, Margin = new Thickness(12),
            Children = { Header("Settings"), compactNavigation, settingsSearch.View, choices }
        };
        var scroll = new ScrollViewer
        {
            Name = "SettingsScroll",
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = root
        };
        var apply = Action("Apply", "ApplySettings", () => { ApplyPendingChanges(); return Task.CompletedTask; });
        var discard = Action("Discard", "DiscardSettings", () => { DiscardPendingChanges(); return Task.CompletedTask; });
        pendingNotice = Label("Unsaved changes", accent);
        pendingNotice.IsVisible = false;
        WorkspaceButtonStyle.SetIcon(apply, WorkspaceIcon.Save);
        WorkspaceButtonStyle.SetIcon(discard, WorkspaceIcon.Reset);
        applyButton = apply;
        discardButton = discard;
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(12, 8), Children = { pendingNotice, discard, apply }
        };
        previewToggle = Action("Show preview", "SettingsTogglePreview", () =>
        {
            expandedPreview = !expandedPreview;
            ArrangeLayout(Bounds.Width);
            return Task.CompletedTask;
        });
        var preview = new Border
        {
            Name = "SettingsPreviewSlot", Margin = new Thickness(8, 12, 12, 8), Padding = new Thickness(10),
            BorderBrush = border, BorderThickness = new Thickness(1),
            Child = new StackPanel { Spacing = 7, Children = { Header("Example terminal"), previewToggle, terminalPreviewComponent.View } }
        };
        var previewScroll = new ScrollViewer
        {
            Name = "SettingsPreviewScroll", HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = preview, VerticalAlignment = VerticalAlignment.Top
        };
        previewScrollHost = previewScroll;
        var layout = new SettingsLayout(navigation, scroll, previewScroll, actions);
        settingsLayout = layout;
        SizeChanged += (_, e) =>
        {
            ArrangeLayout(e.NewSize.Width);
        };
        root.SizeChanged += (_, e) =>
            swatchGrid.Columns = e.NewSize.Width < 248 ? 1 : e.NewSize.Width < 496 ? 2 : e.NewSize.Width < 992 ? 4 : 8;
        Filter();
        Child = layout;
        AutomationProperties.SetName(this, "Desktop settings");
    }

    private static void ConfigureFamilyChoices(ComboBox combo, IEnumerable<string> families)
    {
        combo.ItemsSource = new[] { "Theme default" }.Concat(families.OrderBy(x => x, StringComparer.OrdinalIgnoreCase)).ToArray();
        AutomationProperties.SetName(combo, combo.Name == "SettingsUiFamily" ? "Interface font family" : "Terminal font family");
    }

    private static string? SelectedFamily(ComboBox combo) => combo.SelectedItem as string is "Theme default" ? null : combo.SelectedItem as string;

    private void UpdatePreviewFont()
    {
        var family = terminalFamily.SelectedItem as string;
        var ui = uiFamily.SelectedItem as string;
        var theme = rendered is null ? TerminalTheme.All[0] : TerminalTheme.All.First(theme => theme.Name == rendered.WindowTheme);
        var selected = family is null or "Theme default" ? theme.Roles.DefaultTerminalFamily : family;
        var selectedUi = ui is null or "Theme default" ? theme.Roles.DefaultUiFamily : ui;
        var resolved = AppearanceResolver.Resolve(theme, DesktopPreferences.Default with
            { UiFamily = selectedUi, TerminalFamily = selected, ReducedEffects = reducedEffects.SelectedIndex switch { 1 => true, 2 => false, _ => null } },
            DesktopFontCatalog.Installed.UiFamilies, DesktopFontCatalog.Installed.TerminalFamilies);
        var hidden = rendered?.HiddenFooter ?? default;
        terminalPreviewComponent.Update(resolved, theme,
            rendered?.TerminalFontSize ?? TerminalMetrics.DefaultFontSize, hidden,
            resolved.ReducedEffects);
    }

    private void ResetDraft(SettingsPresentation state)
    {
        rendering = true;
        EnsureFamily(uiFamily, state.UiFamily);
        EnsureFamily(terminalFamily, state.TerminalFamily);
        uiFamily.SelectedItem = state.UiFamily ?? "Theme default";
        terminalFamily.SelectedItem = state.TerminalFamily ?? "Theme default";
        reducedEffects.SelectedIndex = state.ReducedEffects switch { true => 1, false => 2, null => 0 };
        rendering = false;
        UpdatePreviewFont();
    }

    private static void EnsureFamily(ComboBox combo, string? family)
    {
        if (family is null || family == "Theme default") return;
        var choices = (combo.ItemsSource as IEnumerable<string>)?.ToList() ?? [];
        if (choices.Contains(family, StringComparer.OrdinalIgnoreCase)) return;
        choices.Add(family);
        combo.ItemsSource = choices;
    }

    private void AddSection(string title, string searchTerms, params Control[] children) =>
        AddPageSection(title, title, searchTerms, children);

    // A section shows on the page named by its category, which can hold several sections.
    private void AddPageSection(string category, string title, string searchTerms, params Control[] children)
    {
        var content = new StackPanel { Spacing = 10, Children = { Section(title) } };
        foreach (var child in children) content.Children.Add(child);
        var section = new Border
        {
            BorderBrush = border, BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(0, 0, 0, 14), Child = content
        };
        sections.Add((category, searchTerms, section));
        root.Children.Add(section);
    }

    private void Filter()
    {
        if (root.Children.OfType<StackPanel>().FirstOrDefault(panel => panel.Name == "SettingsAppearanceTabs") is { } tabs)
            tabs.IsVisible = selectedTarget.PageId is "themes" or "typography" or "effects";
        foreach (var (title, searchTerms, view) in sections)
        {
            view.IsVisible = category is null || category == title;
        }
        foreach (var (page, button) in categories)
        {
            var active = page == selectedTarget.PageId || page == "themes" && selectedTarget.PageId is ("typography" or "effects");
            button.BorderBrush = active ? accent : border;
            button.BorderThickness = new Thickness(active ? 3 : 1, 0, 0, 0);
        }
        foreach (var (page, tab) in appearanceButtons)
        {
            tab.BorderBrush = page == selectedTarget.PageId ? accent : border;
            tab.BorderThickness = new Thickness(0, 0, 0, page == selectedTarget.PageId ? 2 : 1);
        }
    }

    private void ArrangeLayout(double width)
    {
        if (settingsLayout is null) return;
        var showPreview = selectedTarget.PageId is "themes" or "typography" or "effects" or "terminal";
        settingsLayout.Arrange(width, showPreview);
        var stacked = width < 940;
        if (previewScrollHost is not null)
        {
            previewScrollHost.IsVisible = showPreview;
            previewScrollHost.MaxHeight = stacked ? Math.Max(85, Bounds.Height * 0.4) : double.PositiveInfinity;
        }
        terminalPreviewComponent.View.IsVisible = !stacked || expandedPreview;
        if (previewToggle is not null)
        {
            previewToggle.IsVisible = stacked;
            previewToggle.Content = expandedPreview ? "Hide preview" : "Show preview";
        }
        var narrow = width < 640;
        compactNavigation.IsVisible = narrow;
        if (categoryChoices is not null) categoryChoices.IsVisible = !narrow;
        if (appearanceTabs is not null)
            appearanceTabs.IsVisible = selectedTarget.PageId is "themes" or "typography" or "effects";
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
        button.Click += (_, _) => FieldEdited?.Invoke(new SettingsTarget("themes", "appearance.theme"), theme);
        return button;
    }

    private Control SettingRow(string label, TextBlock value, string buttonName, Func<Task?> action, WorkspaceIcon? icon = null)
    {
        var button = Action(label + "…", buttonName, action);
        if (icon is { } buttonIcon) WorkspaceButtonStyle.SetIcon(button, buttonIcon);
        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"), MinHeight = 38,
            HorizontalAlignment = HorizontalAlignment.Stretch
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
        fieldControls[buttonName] = button;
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

    internal void OfferPerUserGitBash(string? file)
    {
        perUserGitBashFile = file;
        ShowPerUserGitBash();
    }

    // The hint has nothing to say once that file is the custom shell.
    private void ShowPerUserGitBash() => perUserGitBash.IsVisible = perUserGitBashFile is not null &&
        !string.Equals(perUserGitBashFile, rendered?.CustomShell, StringComparison.OrdinalIgnoreCase);

    private void RenderShortcutRows()
    {
        shortcutRows.Children.Clear();
        if (rendered is null) return;
        var terms = (shortcutFilter.Text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        foreach (var line in rendered.KeyboardIndex.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split('\t', 2);
            if (parts.Length != 2 || !terms.All(term => line.Contains(term, StringComparison.OrdinalIgnoreCase))) continue;
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            var chord = Label(parts[1], muted);
            AutomationProperties.SetName(row, $"{parts[0]} {parts[1]}");
            Grid.SetColumn(chord, 1);
            row.Children.Add(Label(parts[0], text));
            row.Children.Add(chord);
            shortcutRows.Children.Add(row);
        }
        if (terms.Length > 0 && shortcutRows.Children.Count == 0)
            shortcutRows.Children.Add(Label("No matching shortcuts", muted));
    }

    internal void Render(SettingsPresentation state)
    {
        // Always restore checkbox state after a rejected click, even for an unchanged model.
        SetFooter(state.HiddenFooter);
        startupChoice.Reload();
        resourceGraphs.IsChecked = state.ShowResourceGraphs;
        var footerResourcesEnabled = state.ResourceHeader == ResourceHeaderMode.Off;
        footerOptions[FooterItems.Cpu].IsEnabled = footerResourcesEnabled;
        footerOptions[FooterItems.Memory].IsEnabled = footerResourcesEnabled;
        resourceGraphs.IsEnabled = footerResourcesEnabled;
        footerResourceHint.IsVisible = !footerResourcesEnabled;
        ctrlWheelZoom.IsChecked = state.CtrlWheelZoom;
        agentFlash.IsChecked = state.FlashOnAgentAttention;
        shellProfile.IsChecked = state.LoadShellProfile;
        if (rendered == state) return;
        var old = rendered;
        rendered = state;
        rendering = true;
        resourceHeader.SelectedIndex = (int)state.ResourceHeader;
        cpuPercent.Value = state.DefaultTerminalCpuBasisPoints / BasisPointsPerPercent;
        rendering = false;
        settingsSearch.SetKeyboardIndex(state.KeyboardIndex);
        if (old?.KeyboardIndex != state.KeyboardIndex) RenderShortcutRows();
        if (applyButton is not null) applyButton.IsEnabled = state.IsDirty;
        if (discardButton is not null) discardButton.IsEnabled = state.IsDirty;
        if (pendingNotice is not null) pendingNotice.IsVisible = state.IsDirty;
        if (applyButton?.Parent is StackPanel actions) actions.IsVisible = state.IsDirty;
        if (old is null || old.UiFamily != state.UiFamily || old.TerminalFamily != state.TerminalFamily ||
            old.ReducedEffects != state.ReducedEffects)
            ResetDraft(state);
        else if (old.Theme != state.Theme || old.WindowTheme != state.WindowTheme ||
            old.TerminalFontSize != state.TerminalFontSize || old.HiddenFooter != state.HiddenFooter)
            UpdatePreviewFont();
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
            var active = name == state.WindowTheme;
            button.BorderBrush = active ? accent : border;
            button.BorderThickness = active ? new Thickness(2) : new Thickness(1);
            AutomationProperties.SetHelpText(button, active ? "Current theme for this window" : "Select for this window only");
        }
        defaultTheme.Content = state.DefaultTheme == state.WindowTheme
            ? $"Default for new windows: {state.WindowTheme}"
            : $"Use {state.WindowTheme} for new windows";
        AutomationProperties.SetHelpText(defaultTheme, $"Saved default theme: {state.DefaultTheme}");
        shellValue.Text = state.Shell;
        customShellValue.Text = state.CustomShell;
        ShowPerUserGitBash();
        domainValue.Text = state.Domain;
        shortcutsValue.Text = state.Shortcuts;
        notice.Text = state.Notice ?? "";
        notice.Foreground = state.Notice is null ? muted : accent;
        notice.IsVisible = state.Notice is not null;
    }
}
