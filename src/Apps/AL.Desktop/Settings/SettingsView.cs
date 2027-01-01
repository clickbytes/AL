using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>Navigation, search, layout and the preview around the pages of Settings.</summary>
internal sealed class SettingsView : ToolPage
{
    private readonly SolidColorBrush text;
    private readonly SolidColorBrush accent;
    private readonly SolidColorBrush border;
    private readonly StackPanel root = new()
    {
        Name = "DesktopSettingsContent", Spacing = 10, Margin = new Thickness(18, 0, 18, 14),
        HorizontalAlignment = HorizontalAlignment.Stretch
    };
    private readonly TextBlock notice = new() { Name = "SettingsNotice", TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly AppearancePage appearance;
    private readonly TerminalPage terminal;
    private readonly SessionsPage sessions;
    private readonly KeyboardPage keyboard;
    private readonly AgentAccountsPage agents;
    private readonly SettingsPage[] pages;
    private readonly Dictionary<string, Button> categories = new(StringComparer.Ordinal);
    private readonly SettingsTerminalPreview terminalPreview = new();
    private readonly SettingsSearchBox settingsSearch;
    private readonly ComboBox compactNavigation = new() { Name = "SettingsCategorySelector", IsVisible = false };
    private readonly StackPanel categoryChoices = new() { Spacing = 4 };
    private readonly Button previewToggle;
    private readonly ScrollViewer previewScroll;
    private readonly SettingsLayout settingsLayout;
    private bool expandedPreview;
    private bool syncingCategory;
    private SettingsTarget selectedTarget = new("appearance");
    private SettingsPresentation? rendered;

    internal AgentAccountsView AgentAccounts => agents.Accounts;
    internal Func<Task>? ConfigureAssistant { set => agents.ConfigureAssistant = value; }
    internal SettingsChoiceList ShellList => sessions.ShellList;
    internal SettingsChoiceList LimitGroupList => sessions.LimitGroupList;
    internal event Action? AgentProfilesChanged;

    internal event Action<SettingsTarget, object?>? FieldEdited;
    internal event Action<string>? ResetRequested;
    internal event Action? FollowSettingsTheme;
    internal event Action? EditDomainLimits;
    internal event Action? SessionsOpened;

    /// <summary>A shortcut is being recorded: the window leaves every key to it.</summary>
    internal bool IsRecordingShortcut => keyboard.IsRecording;

    internal bool DomainLimitsEnabled { set => sessions.GroupLimitsEnabled = value; }

    internal SettingsView(SolidColorBrush background, SolidColorBrush text,
        SolidColorBrush muted, SolidColorBrush accent, SolidColorBrush border, SolidColorBrush alert,
        Func<bool> reopensLastSession, Action<bool> saveReopensLastSession,
        Action<string> reportStartupFailure, AgentSignInStates signIns)
        : base("Settings", "Changes are saved at once.", text, muted)
    {
        this.text = text;
        this.accent = accent;
        this.border = border;
        var brushes = new SettingsBrushes(text, muted, accent, border, alert);
        appearance = new AppearancePage(brushes);
        terminal = new TerminalPage(brushes);
        sessions = new SessionsPage(brushes, reopensLastSession, saveReopensLastSession, reportStartupFailure);
        keyboard = new KeyboardPage(brushes);
        agents = new AgentAccountsPage(brushes, signIns);
        pages = [appearance, terminal, sessions, keyboard, agents, new FeaturesPage(brushes)];
        appearance.FollowSettingsTheme += () => FollowSettingsTheme?.Invoke();
        sessions.EditGroupLimits += () => EditDomainLimits?.Invoke();
        agents.Accounts.ProfilesChanged += () => AgentProfilesChanged?.Invoke();

        settingsSearch = new SettingsSearchBox(target => NavigateTo(target), background, text, muted, accent, border);
        Background = background;
        Name = "DesktopSettings";
        root.Children.Add(notice);
        foreach (var page in pages)
        {
            page.FieldEdited += (target, value) => FieldEdited?.Invoke(target, value);
            page.ResetRequested += id => ResetRequested?.Invoke(id);
            root.Children.Add(page);
        }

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
            var pageId = route.PageId;
            var button = WorkspaceButtonStyle.CreateOutline(route.Label, text, border, "SettingsPage" + pageId);
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            WorkspaceButtonStyle.SetIcon(button, route.Icon);
            button.Click += (_, _) => NavigateTo(new SettingsTarget(pageId));
            categories.Add(pageId, button);
            categoryChoices.Children.Add(button);
        }
        var navigation = new StackPanel
        {
            Spacing = 8, Margin = new Thickness(0, 0, 12, 0),
            Children = { compactNavigation, settingsSearch.View, categoryChoices }
        };
        var scroll = new ScrollViewer
        {
            Name = "SettingsScroll",
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = root
        };
        previewToggle = WorkspaceButtonStyle.CreateOutline("Show preview", text, border, "SettingsTogglePreview");
        previewToggle.Click += (_, _) =>
        {
            expandedPreview = !expandedPreview;
            ArrangeLayout(settingsLayout!.Bounds.Width);
        };
        var preview = new Border
        {
            Name = "SettingsPreviewSlot", Margin = new Thickness(8, 0, 0, 8), Padding = new Thickness(10),
            BorderBrush = border, BorderThickness = new Thickness(1),
            Child = new StackPanel { Spacing = 7, Children = { Header("Preview"), previewToggle, terminalPreview.View } }
        };
        previewScroll = new ScrollViewer
        {
            Name = "SettingsPreviewScroll", HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = preview, VerticalAlignment = VerticalAlignment.Top
        };
        settingsLayout = new SettingsLayout(navigation, scroll, previewScroll);
        settingsLayout.SizeChanged += (_, e) => ArrangeLayout(e.NewSize.Width);
        SetBody(settingsLayout, scrolls: false);
        AutomationProperties.SetName(this, "Desktop settings");
        NavigateTo(selectedTarget);
    }

    internal void NavigateTo(SettingsTarget target)
    {
        var index = SettingsNavigation.IndexOf(target.PageId);
        if (index < 0) return;
        selectedTarget = target;
        syncingCategory = true;
        compactNavigation.SelectedIndex = index;
        syncingCategory = false;
        terminalPreview.ShowEffectsSample(target.PageId == appearance.PageId);
        ArrangeLayout(settingsLayout.Bounds.Width);
        ShowSelectedPage();
        sessions.ReloadStartupChoice();
        if (target.PageId == sessions.PageId) SessionsOpened?.Invoke();
        if (target.PageId == agents.PageId && TopLevel.GetTopLevel(agents) is not null) agents.Accounts.Reload();
        if (target.Filter is { } text && target.PageId == keyboard.PageId) keyboard.ShowFilter(text);
        if (target.FieldId is not { } field) return;
        if (pages.Single(page => page.PageId == target.PageId).FindField(field) is { } control)
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (selectedTarget != target || !control.IsEffectivelyVisible) return;
                control.BringIntoView();
                control.Focus();
            }, Avalonia.Threading.DispatcherPriority.Loaded);
    }

    // Escape reaches Settings through this: the search first, then an edited text, then an open account form.
    internal bool TryClearSearch() => settingsSearch.TryClear() || sessions.TryRevertText() ||
        selectedTarget.PageId == agents.PageId && agents.Accounts.TryCancelEdit();

    // A window that closes takes what was typed and not yet left. A refused value is dropped with the window.
    internal void SubmitPendingText() => sessions.SubmitPendingText();

    // The next Render shows every stored value again, also the ones that the person changed on the page.
    internal void ForgetShown()
    {
        rendered = null;
        sessions.RevertText();
    }

    internal void OfferPerUserGitBash(string? file) => sessions.OfferPerUserGitBash(file);

    internal void Render(SettingsPresentation state)
    {
        var old = rendered;
        rendered = state;
        var changed = old != state;
        // Pages restore their controls after a rejected click, even for an unchanged model.
        foreach (var page in pages) page.Show(state, changed);
        if (!changed) return;
        settingsSearch.SetKeys(state.Keys, state.Features);
        ShowPreview(state);
        notice.Text = state.Notice is { } message ? $"! {message}" : "";
        notice.Foreground = state.Notice is null ? text : accent;
        notice.IsVisible = state.Notice is not null;
    }

    private void ShowPreview(SettingsPresentation state)
    {
        var theme = TerminalTheme.All.First(item => item.Name == state.Theme);
        var resolved = AppearanceResolver.Resolve(theme, new AppearanceChoices(
                state.UiFamily ?? theme.Roles.DefaultUiFamily,
                state.TerminalFamily ?? theme.Roles.DefaultTerminalFamily, state.ReducedEffects),
            DesktopFontCatalog.Installed.UiFamilies, DesktopFontCatalog.Installed.TerminalFamilies);
        terminalPreview.Update(resolved, theme, state.TerminalFontSize, state.HiddenFooter, resolved.ReducedEffects,
            state.CursorShape);
    }

    private void ShowSelectedPage()
    {
        foreach (var page in pages) page.IsVisible = page.PageId == selectedTarget.PageId;
        foreach (var (pageId, button) in categories)
        {
            var active = pageId == selectedTarget.PageId;
            button.BorderBrush = active ? accent : border;
            button.BorderThickness = new Thickness(active ? 3 : 1, 0, 0, 0);
        }
    }

    private void ArrangeLayout(double width)
    {
        var showPreview = selectedTarget.PageId == appearance.PageId || selectedTarget.PageId == terminal.PageId;
        settingsLayout.Arrange(width, showPreview);
        var stacked = width < 940;
        previewScroll.IsVisible = showPreview;
        previewScroll.MaxHeight = stacked ? Math.Max(85, settingsLayout.Bounds.Height * 0.4) : double.PositiveInfinity;
        terminalPreview.View.IsVisible = !stacked || expandedPreview;
        previewToggle.IsVisible = stacked;
        previewToggle.Content = expandedPreview ? "Hide preview" : "Show preview";
        var narrow = width < 640;
        compactNavigation.IsVisible = narrow;
        categoryChoices.IsVisible = !narrow;
    }

    private TextBlock Header(string title) => new()
    {
        Text = title, Foreground = text, FontSize = WorkspaceStyle.FontSize + 2, FontWeight = FontWeight.SemiBold
    };
}
