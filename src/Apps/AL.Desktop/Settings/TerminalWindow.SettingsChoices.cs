namespace AL.Desktop;

// The lists of Settings whose choices depend on the session host.
internal sealed partial class TerminalWindow
{
    private DefaultShellSelection? shellSelection;
    private LimitGroupSelection? limitGroupSelection;

    private void ConfigureSettingsChoices(SettingsView view)
    {
        shellSelection = new DefaultShellSelection(view.ShellList);
        shellSelection.Chosen += shell => SaveSetting(new("sessions", "sessions.shell"), shell);
        limitGroupSelection = new LimitGroupSelection(view.LimitGroupList, controller.ReadDomainsAsync);
        limitGroupSelection.Chosen += domain => SaveSetting(new("sessions", "sessions.domain"), domain);
        view.SessionsOpened += () =>
        {
            limitGroupSelection.Forget();
            RefreshSettingsChoices();
        };
        view.ShellList.ReconnectRequested += () => _ = UiCommand.RunAsync(ReconnectAsync, "Reconnect");
        view.LimitGroupList.ReconnectRequested += () => _ = UiCommand.RunAsync(ReconnectAsync, "Reconnect");
    }

    private void RefreshSettingsChoices()
    {
        if (closing || settingsView is null) return;
        var connected = controller.Connected;
        shellSelection?.Show(defaultShell,
            defaultShell is null ? "Automatic" : ShellChoiceName(defaultShell), OfferedShells, connected, ShellChoiceName);
        limitGroupSelection?.Show(preferredDomain, connected);
        settingsView.DomainLimitsEnabled = connected;
    }
}
