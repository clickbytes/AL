using AL.Session.Contracts;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls;
using Avalonia;

namespace AL.Desktop;

internal sealed class OptionsBindings(TerminalWindow ui)
{
    internal SettingsView? settingsView;
    internal FeatureLifetime Features { get; } = new();

    internal IEnumerable<TerminalWindow> PreferenceWindows() =>
        Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime
            ? lifetime.Windows.OfType<TerminalWindow>().Append(ui).Distinct().ToArray()
            : [ui];

    private PaneFooters Footers => field ??= new(ui.paneState, ui.settings, ui.Seen, OpenFooterMetric,
        (id, path) => ui.FileTools.OpenPaneFolder(id, path), path => ui.FileTools.Collection.Remember(path),
        (session, pane) => ui.TabBar.tabCpu.History(ui.TabBar.ScreenCpuTarget(session, pane).Key));
    internal void RefreshFooters(bool sample) => Footers.Refresh(sample);
    internal void RefreshFooterMetrics() => Footers.RefreshFooterMetrics();

    private void OpenFooterMetric(Guid id, Control anchor, bool memory) =>
        ui.Monitoring.ShowPaneResources(id, anchor, memory ? ResourceHistoryMetric.Memory : ResourceHistoryMetric.Cpu, openAbove: true);

    private WindowPreferences Preferences => field ??= new(ui.settings, ui.Programs.launchDefaults, ui.AppearanceUi.theming, ui.paneState, ui.InputUi.Shortcuts,
        ui.Seen, ui.Notices, value => ui.AppearanceUi.appearancePreferences = value, theme => ui.AppearanceUi.ApplyTheme(theme),
        () => ui.Toolbar.refreshCommandFinder?.Invoke(), ui.Agents.WaitingAgents.ShowWaitingAgents, RefreshSettingsView,
        () => RefreshFooters(true), ui.Toolbar.RefreshScreenLaunchFeedback);
    internal void LoadDesktopPreferences()
    {
        Preferences.Load();
        ApplyFeatures(ui.settings.Current.Features);
    }

    private void ApplyFeatures(DesktopFeatures features)
    {
        Features.Apply(features);
        ui.AssistantUi.ApplyFeatures(features);
        ui.parts.Tools.Ports.SetEnabled(features.IsEnabled(DesktopFeature.Ports));
        ui.FileTools.Browser.Enabled = features.IsEnabled(DesktopFeature.Files);
        if (!features.IsEnabled(DesktopFeature.Files)) ui.Panels.dockFiles?.InvalidatePending();
        ui.sessionOverview?.ShowFilesLink(features.IsEnabled(DesktopFeature.Files));
        if (!features.IsEnabled(DesktopFeature.Files) && ui.FileTools.ShowingFiles) ui.tools.Leave();
        ui.Panels.rightDock.SetFeatures(features);
        ui.Panels.SyncDock();
    }
    internal void RefreshInputPreferences(DesktopPreferences preferences) => Preferences.RefreshInput(preferences);

    internal void FollowPreferences()
    {
        var applied = ui.settings.Current.Features;
        var follower = new PreferenceFollower(ui.Services.Preferences, saved =>
        {
            if (ui.closing) return;
            var before = ui.settings.Current.Features;
            Preferences.Apply(saved);
            if (before != saved.Features || applied != saved.Features)
            {
                applied = saved.Features;
                ApplyFeatures(saved.Features);
                if (ui.palette.IsVisible) ui.palette.Dismiss();
            }
        });
        ui.Opened += (_, _) => follower.Follow();
        ui.Closed += (_, _) => follower.Stop();
    }

    private PreferenceEdits Edits => field ??= new(ui.settings, ui.Services.Preferences, ui.AppearanceUi.themeSelection, ui.LayoutUpdates, ui.Seen,
        ui.Dialogs, ui.Notices, TerminalWindow.SetStartup, ui.Programs.ShellChoiceName, () => settingsView?.ForgetShown(), RefreshSettingsView);

    private SettingsChoices Choices => field ??= new(ui.controller, ui.Seen, ui.Programs.launchDefaults, () => ui.Programs.OfferedShells,
        ui.Programs.ShellChoiceName, Edits.SaveSetting, ui.Panels.ReconnectAsync);
    internal void RefreshSettingsChoices() => Choices.Refresh(settingsView);

    internal SettingsView BuildSettingsView()
    {
        var view = new SettingsView(ui.AppearanceUi.ThemeBackground, ui.Text, ui.Muted, ui.Accent, ui.AppearanceUi.ThemeBorder, ui.AppearanceUi.ThemeAlert,
            () => TerminalWindow.StartupEnabled, TerminalWindow.SetStartup, message => ui.Notify(message, NoticeSeverity.Failure), ui.Services.SignIns);
        view.EditDomainLimits += () => _ = UiCommand.RunAsync(ui.Monitoring.EditDomainLimitsAsync, "Edit group limits");
        view.FollowSettingsTheme += () => ui.AppearanceUi.CommitTheme(null);
        settingsView = view;
        Choices.Bind(view);
        view.ConfigureAssistant = ui.AssistantUi.ConfigureAssistantAsync;
        view.AgentAccounts.Dialogs = AgentDialogs.For(ui, () => ui.Dialogs.Theme) with
        {
            SignIn = async id => await ui.Agents.StartAgentAsync(new AgentLaunch(id, AgentStartMode.SignIn)) is not null,
            Start = id => ui.Agents.StartAgentAsync(new AgentLaunch(id)),
            StartElsewhere = id => ui.Agents.StartAgentAsync(new AgentLaunch(id, AskFolder: true)),
            ApproveProgram = ui.Agents.ApproveAgentProgramAsync,
            ProgramApproved = ui.Services.Accounts.AnnounceApproval
        };
        view.AgentAccounts.FollowAlertColors(ui.AppearanceUi.ThemeWarning, ui.AppearanceUi.ThemeAlert);
        view.AgentProfilesChanged += () => _ = ui.Services.Accounts.ReloadAsync();
        view.FieldEdited += Edits.SaveSetting;
        view.ResetRequested += page => _ = UiCommand.RunAsync(() => Edits.ResetSettingsPageAsync(page), "Reset settings");
        RefreshSettingsView();
        return view;
    }

    internal void RefreshSettingsView()
    {
        if (ui.closing || settingsView is null) return;
        settingsView.Render(ui.settings.Present(ui.AppearanceUi.committedTheme, ui.AppearanceUi.themeSelection.Own is not null, ui.InputUi.bindings));
        RefreshSettingsChoices();
    }
    internal Task<bool> OpenSettingsAsync() => ui.tools.OpenAsync("Settings");

    internal async Task OpenSettingsTargetAsync(SettingsTarget target)
    {
        if (await OpenSettingsAsync() && ui.tools.Current == "Settings")
            settingsView?.NavigateTo(target);
    }
}
