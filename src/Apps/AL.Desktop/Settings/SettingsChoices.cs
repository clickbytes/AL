namespace AL.Desktop;

// The lists of Settings whose choices depend on the session host.
internal sealed class SettingsChoices(
    SessionController controller, IWindowLife life, LaunchDefaults defaults, Func<IReadOnlyList<string>> offeredShells,
    Func<string, string> shellName, Action<SettingsTarget, object?> save, Func<Task> reconnect)
{
    private DefaultShellSelection? shellSelection;
    private LimitGroupSelection? limitGroupSelection;

    internal void Bind(SettingsView view)
    {
        shellSelection = new DefaultShellSelection(view.ShellList);
        shellSelection.Chosen += shell => save(new("sessions", "sessions.shell"), shell);
        limitGroupSelection = new LimitGroupSelection(view.LimitGroupList, controller.ReadDomainsAsync);
        limitGroupSelection.Chosen += domain => save(new("sessions", "sessions.domain"), domain);
        view.SessionsOpened += () =>
        {
            limitGroupSelection.Forget();
            Refresh(view);
        };
        view.ShellList.ReconnectRequested += () => _ = UiCommand.RunAsync(reconnect, "Reconnect");
        view.LimitGroupList.ReconnectRequested += () => _ = UiCommand.RunAsync(reconnect, "Reconnect");
    }

    internal void Refresh(SettingsView? settingsView)
    {
        if (life.Ending || settingsView is null) return;
        var connected = controller.Connected;
        shellSelection?.Show(defaults.Shell,
            defaults.Shell is null ? "Automatic" : shellName(defaults.Shell), offeredShells(), connected, shellName);
        limitGroupSelection?.Show(defaults.Domain, connected);
        settingsView.DomainLimitsEnabled = connected;
    }
}
