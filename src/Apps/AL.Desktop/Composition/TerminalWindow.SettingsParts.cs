using AL.Session.Contracts;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private readonly SettingsPresenter settings = new(DesktopPreferencesStore.Open);
    private SettingsView? settingsView;

    private IEnumerable<TerminalWindow> PreferenceWindows() =>
        Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime
            ? lifetime.Windows.OfType<TerminalWindow>().Append(this).Distinct().ToArray()
            : [this];

    internal PerUserGitBash PerUserShell { get; set; } = PerUserGitBash.OfThisUser;

    private PaneFooters Footers => field ??= new(paneState, settings, Seen, OpenFooterMetric,
        (id, path) => OpenPaneFolder(id, path), path => Collection.Remember(path),
        (session, pane) => tabCpu.History(ScreenCpuTarget(session, pane).Key));
    private void RefreshFooters(bool sample) => Footers.Refresh(sample);
    private void RefreshFooterMetrics() => Footers.RefreshFooterMetrics();

    private void OpenFooterMetric(Guid id, Control anchor, bool memory) =>
        ShowPaneResources(id, anchor, memory ? ResourceHistoryMetric.Memory : ResourceHistoryMetric.Cpu, openAbove: true);

    private WindowPreferences Preferences => field ??= new(settings, launchDefaults, theming, paneState, Shortcuts,
        Seen, Notices, value => appearancePreferences = value, theme => ApplyTheme(theme),
        () => refreshCommandFinder?.Invoke(), WaitingAgents.ShowWaitingAgents, RefreshSettingsView,
        () => RefreshFooters(true), RefreshScreenLaunchFeedback);
    private void LoadDesktopPreferences() => Preferences.Load();
    private void RefreshInputPreferences(DesktopPreferences preferences) => Preferences.RefreshInput(preferences);

    private void FollowPreferences()
    {
        var follower = new PreferenceFollower(Services.Preferences, Preferences.Apply);
        Opened += (_, _) => follower.Follow();
        Closed += (_, _) => follower.Stop();
    }

    private PreferenceEdits Edits => field ??= new(settings, Services.Preferences, themeSelection, LayoutUpdates, Seen,
        Dialogs, Notices, SetStartup, ShellChoiceName, () => settingsView?.ForgetShown(), RefreshSettingsView);
    private SettingsChoices Choices => field ??= new(controller, Seen, launchDefaults, () => OfferedShells,
        ShellChoiceName, Edits.SaveSetting, ReconnectAsync);
    private void RefreshSettingsChoices() => Choices.Refresh(settingsView);

    private SettingsView BuildSettingsView()
    {
        var view = new SettingsView(ThemeBackground, Text, Muted, Accent, ThemeBorder, ThemeAlert,
            () => StartupEnabled, SetStartup, message => Notify(message, NoticeSeverity.Failure), Services.SignIns);
        view.EditDomainLimits += () => _ = UiCommand.RunAsync(EditDomainLimitsAsync, "Edit group limits");
        view.FollowSettingsTheme += () => CommitTheme(null);
        settingsView = view;
        Choices.Bind(view);
        view.ConfigureAssistant = ConfigureAssistantAsync;
        view.AgentAccounts.Dialogs = AgentDialogs.For(this, () => Dialogs.Theme) with
        {
            SignIn = async id => await StartAgentAsync(new AgentLaunch(id, AgentStartMode.SignIn)) is not null,
            Start = id => StartAgentAsync(new AgentLaunch(id)),
            StartElsewhere = id => StartAgentAsync(new AgentLaunch(id, AskFolder: true)),
            ApproveProgram = ApproveAgentProgramAsync,
            ProgramApproved = Services.Accounts.AnnounceApproval
        };
        view.AgentAccounts.FollowAlertColors(ThemeWarning, ThemeAlert);
        view.AgentProfilesChanged += () => _ = Services.Accounts.ReloadAsync();
        view.FieldEdited += Edits.SaveSetting;
        view.ResetRequested += page => _ = UiCommand.RunAsync(() => Edits.ResetSettingsPageAsync(page), "Reset settings");
        RefreshSettingsView();
        return view;
    }

    private void RefreshSettingsView()
    {
        if (closing || settingsView is null) return;
        settingsView.Render(settings.Present(committedTheme, themeSelection.Own is not null, bindings));
        RefreshSettingsChoices();
    }

    private Task<bool> OpenSettingsAsync() => tools.OpenAsync("Settings");

    private async Task OpenSettingsTargetAsync(SettingsTarget target)
    {
        if (await OpenSettingsAsync() && tools.Current == "Settings")
            settingsView?.NavigateTo(target);
    }
}
