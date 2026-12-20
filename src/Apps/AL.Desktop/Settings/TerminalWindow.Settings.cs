using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private readonly SettingsPresenter settings = new(DesktopPreferencesStore.Open);
    private SettingsView? settingsView;
    private FooterItems hiddenFooter => settings.HiddenFooter;

    private IEnumerable<TerminalWindow> PreferenceWindows() =>
        Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime
            ? lifetime.Windows.OfType<TerminalWindow>().Append(this).Distinct().ToArray()
            : [this];

    private void ChangeTerminalFont(int? size)
    {
        if (closing || size is int value && !DesktopPreferences.FontChoices.Contains(value)) return;
        if (CommitDesktopPreferences(saved => saved with { TerminalFontSize = size }) is not { } committed)
        {
            RefreshSettingsView();
            return;
        }
        foreach (var window in PreferenceWindows())
        {
            if (window.closing) continue;
            window.settings.AcceptTerminalFont(committed.TerminalFontSize);
            window.RefreshTerminalStyle(window.controller.Current?.Id);
            foreach (var pane in window.panes.Values)
                pane.SetFontSize(window.settings.TerminalFontSize, isOverride: false);
            window.RefreshSettingsView();
        }
    }

    private void RefreshFooters(bool sample)
    {
        primaryFooter.Update(controller, hiddenFooter, sample);
        foreach (var pane in panes.Values) pane.Footer.Update(pane.Controller, hiddenFooter, sample);
    }

    private void ChangeFooter(FooterItems field, bool visible)
    {
        if (closing) return;
        if (settings.ChangeFooter(field, visible) is { } committed)
        {
            // Hidden windows share the same preferences even while absent from session navigation.
            foreach (var window in PreferenceWindows())
            {
                if (window.closing) continue;
                window.settings.AcceptFooter(committed);
                if (window != this) window.settingsView?.SetFooter(committed);
                window.RefreshFooters(true);
            }
        }
        else ShowPreferenceNotice();
        RefreshSettingsView();
    }

    private void LoadDesktopPreferences()
    {
        var saved = settings.Load();
        themeSelection.Commit(TerminalTheme.All.Single(theme => theme.Name == saved.Theme));
        settingsView?.SetFooter(hiddenFooter);
        defaultShell = saved.Shell;
        preferredDomain = saved.Domain;
        bindings = ShortcutSelection.From(saved);
        ShowPreferenceNotice();
    }

    private void ShowPreferenceNotice()
    {
        if (settings.Notice is { } warning) controller.SetMessage(warning);
    }

    private bool SaveDesktopPreferences(Func<DesktopPreferences, DesktopPreferences> update) =>
        CommitDesktopPreferences(update) is not null;

    private DesktopPreferences? CommitDesktopPreferences(Func<DesktopPreferences, DesktopPreferences> update)
    {
        if (closing) return null;
        var committed = settings.Commit(update);
        if (committed is null) ShowPreferenceNotice();
        return committed;
    }

    private Control BuildSettingsView()
    {
        var view = new SettingsView(ThemeBackground, Text, Muted, Accent, ThemeBorder);
        view.ThemeSelected += theme =>
        {
            CommitTheme(theme);
            RefreshSettingsView();
        };
        view.MakeDefaultTheme += () =>
        {
            if (closing) return;
            if (settings.MakeDefault(committedTheme.Name))
                controller.SetMessage($"New windows use {settings.PreferredTheme}.");
            else ShowPreferenceNotice();
            RefreshSettingsView();
        };
        view.ChooseTheme += async () => { await ChooseTheme(); RefreshSettingsView(); };
        view.ChooseDefaultShell += async () => { await ChooseDefaultShellAsync(); RefreshSettingsView(); };
        view.ChooseAdmissionDomain += async () => { await ChooseDomainAsync(); RefreshSettingsView(); };
        view.ChooseShortcuts += async () => { await ChooseAlcShortcutsAsync(); RefreshSettingsView(); };
        settingsView = view;
        view.FooterChanged += ChangeFooter;
        view.TerminalFontChanged += ChangeTerminalFont;
        RefreshSettingsView();
        return view;
    }

    private void RefreshSettingsView()
    {
        if (closing || settingsView is null) return;
        var index = string.Join(" ", bindings.Keys.Select((key, i) =>
            $"{ShortcutSelection.Actions[i].Name} {ShortcutText(key)}"));
        settingsView.Render(settings.Present(committedTheme, defaultShell, preferredDomain, AlcShortcutText,
            PaletteShortcutText, controller.Connected ? controller.Shells : []) with { KeyboardIndex = index });
    }

    private Task OpenSettingsAsync()
    {
        tools.Open("Settings");
        return Task.CompletedTask;
    }
}
