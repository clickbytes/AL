namespace AL.Desktop;

internal sealed class PreferenceEdits(
    SettingsPresenter settings, PreferenceBroadcast preferences, ThemeSelection themeSelection, ILayoutSaver layout,
    IWindowLife life, IDialogs dialogs, INotices notices, Action<bool> setStartup, Func<string, string> shellName,
    Action forgetShown, Action refresh)
{
    /// <summary>Saves what the person just set in Settings.</summary>
    internal void SaveSetting(SettingsTarget target, object? value)
    {
        if (life.Ending) return;
        if (!settings.Save(target, value))
        {
            ShowSaveFailure();
            return;
        }
        // A theme chosen in Settings is meant to be seen here too.
        if (target.FieldId == "appearance.theme" && themeSelection.Own is not null)
        {
            themeSelection.Commit(null);
            layout.Changed();
        }
        preferences.Publish(settings.Current);
        if (Announce(target, value) is { } done) notices.Post(done, NoticeSeverity.Success);
    }

    // A setting whose new value is easy to miss says that it was set.
    private string? Announce(SettingsTarget target, object? value) => target.FieldId switch
    {
        "appearance.theme" => $"Theme saved · {settings.Current.Theme}",
        "sessions.shell" => value is string shell
            ? $"Default shell set to {shellName(shell)}." : "Default shell set to Automatic.",
        "sessions.domain" => $"Limit group for new terminals set to {LimitGroups.Label(value as string)}.",
        "sessions.customShell" => value is CustomShellSettings custom
            ? $"Custom shell set to {custom.FileName}." : "Custom shell removed.",
        _ => null
    };

    // One confirmation, one save.
    internal async Task ResetSettingsPageAsync(string page)
    {
        if (SettingsPageReset.For(page) is not { } reset ||
            !await dialogs.ConfirmAsync(reset.Title, reset.Message, "Reset", ConfirmationKind.Neutral, WorkspaceIcon.Reset) ||
            life.Ending)
            return;
        if (settings.Commit(reset.Patch) is not { } committed)
        {
            ShowSaveFailure();
            return;
        }
        var savedStartup = true;
        if (reset.ResetsStartup)
        {
            try { setStartup(true); }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException)
            {
                savedStartup = false;
                notices.Post("Page reset. The startup choice could not be saved.", NoticeSeverity.Failure);
            }
        }
        if (reset.ResetsTheme && themeSelection.Own is not null)
        {
            themeSelection.Commit(null);
            layout.Changed();
        }
        forgetShown();
        preferences.Publish(committed);
        if (savedStartup) notices.Post("Page settings reset and saved.", NoticeSeverity.Success);
    }

    // Every control shows the stored value again.
    private void ShowSaveFailure()
    {
        if (settings.Notice is { } reason) notices.Post(reason, NoticeSeverity.Failure);
        forgetShown();
        refresh();
    }
}
