namespace AL.Desktop;

internal sealed class WindowPreferences(
    SettingsPresenter settings, LaunchDefaults defaults, WindowTheme theme, IPanes panes, ShortcutBindings shortcuts,
    IWindowLife life, INotices notices, Action<DesktopPreferences> appearance, Action<TerminalTheme> applyTheme,
    Action refreshFinder, Action waiting, Action refreshSettings, Action refreshFooter, Action refreshLaunch)
{
    internal void Load()
    {
        var saved = settings.Load();
        appearance(saved);
        theme.Selection.Follow(ThemeOf(saved));
        defaults.Shell = saved.Shell;
        defaults.Domain = saved.Domain;
        shortcuts.Selection = ShortcutSelection.From(saved);
        shortcuts.ShowShortcutHints();
        if (settings.Notice is { } warning) notices.Post(warning, NoticeSeverity.Warning);
    }

    internal void Apply(DesktopPreferences committed)
    {
        if (life.Ending) return;
        appearance(committed);
        settings.AcceptAppearance(committed);
        defaults.Shell = committed.Shell;
        defaults.Domain = committed.Domain;
        theme.Selection.Follow(ThemeOf(committed));
        applyTheme(theme.Selection.Previewing ? theme.Shown : theme.Committed);
        foreach (var pane in panes.Views.Values)
            pane.SetFontSize(settings.TerminalFontSize, isOverride: false);
        RefreshInput(committed);
        refreshFooter();
        refreshLaunch();
    }

    internal void RefreshInput(DesktopPreferences preferences)
    {
        shortcuts.Selection = ShortcutSelection.From(preferences);
        var input = TerminalInputOptions.From(shortcuts.Selection, preferences);
        foreach (var pane in panes.Views.Values)
            pane.Terminal.SetInputPreferences(input);
        refreshFinder();
        shortcuts.ShowShortcutHints();
        waiting();
        refreshSettings();
    }

    private static TerminalTheme ThemeOf(DesktopPreferences saved) =>
        TerminalTheme.All.Single(theme => theme.Name == saved.Theme);
}
