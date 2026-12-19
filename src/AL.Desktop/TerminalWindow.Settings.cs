using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private DesktopPreferencesStore? preferenceStore;
    private string? preferenceNotice;
    private string preferredTheme = DesktopPreferences.Default.Theme;
    private SettingsView? settingsView;

    private void LoadDesktopPreferences()
    {
        var saved = DesktopPreferences.Default;
        try
        {
            preferenceStore = DesktopPreferencesStore.Open();
            (saved, preferenceNotice) = preferenceStore.Read();
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            preferenceNotice = "Desktop preferences could not be read. Using defaults.";
        }

        committedTheme = TerminalTheme.All.Single(theme => theme.Name == saved.Theme);
        preferredTheme = saved.Theme;
        defaultShell = saved.Shell;
        preferredDomain = saved.Domain;
        alcShortcut = saved.CommandsShortcut;
        paletteShortcut = saved.PaletteShortcut;
        if (preferenceNotice is not null)
            controller.SetMessage(preferenceNotice);
    }

    private bool SaveDesktopPreferences(Func<DesktopPreferences, DesktopPreferences> update)
    {
        try
        {
            preferenceStore ??= DesktopPreferencesStore.Open();
            preferenceStore.Update(update);
            preferenceNotice = null;
            return true;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            preferenceNotice = "Desktop preferences could not be saved. Existing settings are unchanged.";
            controller.SetMessage(preferenceNotice);
            return false;
        }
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
            if (SaveDesktopPreferences(current => current with { Theme = committedTheme.Name }))
            {
                preferredTheme = committedTheme.Name;
                controller.SetMessage($"New windows use {preferredTheme}.");
            }
            RefreshSettingsView();
        };
        view.ChooseTheme += async () => { await ChooseTheme(); RefreshSettingsView(); };
        view.ChooseDefaultShell += async () => { await ChooseDefaultShellAsync(); RefreshSettingsView(); };
        view.ChooseAdmissionDomain += async () => { await ChooseDomainAsync(); RefreshSettingsView(); };
        view.ChooseShortcuts += async () => { await ChooseAlcShortcutsAsync(); RefreshSettingsView(); };
        settingsView = view;
        RefreshSettingsView();
        return view;
    }

    private void RefreshSettingsView()
    {
        settingsView?.Update(committedTheme, preferredTheme, defaultShell, preferredDomain,
            AlcShortcutText, PaletteShortcutText, controller.Connected ? controller.Shells : [], preferenceNotice);
    }

    private Task OpenSettingsAsync()
    {
        tools.Open("Settings");
        return Task.CompletedTask;
    }
}
