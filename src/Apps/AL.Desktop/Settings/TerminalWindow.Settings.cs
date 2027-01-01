using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private readonly SettingsPresenter settings = new(DesktopPreferencesStore.Open);
    private SettingsView? settingsView;

    private IEnumerable<TerminalWindow> PreferenceWindows() =>
        Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime
            ? lifetime.Windows.OfType<TerminalWindow>().Append(this).Distinct().ToArray()
            : [this];

    private void RefreshFooters(bool sample)
    {
        primaryFooter.OpenFolder = path => OpenPaneFolder(PrimaryViewId, path);
        primaryFooter.FolderChanged = path => Collection.Remember(path);
        primaryFooter.OpenMetric = (anchor, memory) =>
        {
            if (PrimaryViewId is Guid id) OpenFooterMetric(id, anchor, memory);
        };
        primaryFooter.Update(controller, settings.HiddenFooter, sample);
        foreach (var pane in panes.Values)
        {
            pane.Footer.OpenMetric = (anchor, memory) => OpenFooterMetric(pane.PaneId, anchor, memory);
            pane.Footer.OpenFolder = path => OpenPaneFolder(pane.PaneId, path);
            pane.Footer.FolderChanged = path => Collection.Remember(path);
            pane.Footer.Update(pane.Controller, settings.HiddenFooter, sample);
        }
        RefreshFooterMetrics();
    }

    private void OpenFooterMetric(Guid id, Control anchor, bool memory) =>
        ShowPaneResources(id, anchor, memory ? ResourceHistoryMetric.Memory : ResourceHistoryMetric.Cpu, openAbove: true);

    private void RefreshFooterMetrics()
    {
        if (closing) return;
        var now = System.Diagnostics.Stopwatch.GetTimestamp();
        if (primaryPinnedResourceHistory is not null && primaryPinnedResourcePane != PrimaryViewId)
        {
            terminalArea.Children.Remove(primaryPinnedResourceHistory);
            primaryPinnedResourceHistory = null;
            primaryPinnedResourcePane = null;
        }
        var primaryHistory = Update(primaryFooter, controller, PrimaryViewId);
        var mode = settings.Current.ResourceHeader;
        primaryPaneHeader.UpdateResources(mode, primaryHistory, now);
        var showTerminalPins = mode == ResourceHeaderMode.Off;
        if (primaryPinnedResourceHistory is { } primaryPin)
        {
            primaryPin.IsVisible = showTerminalPins;
            if (showTerminalPins) primaryPin.Update(primaryHistory, now);
        }
        foreach (var pane in panes.Values)
        {
            var history = Update(pane.Footer, pane.Controller, pane.PaneId);
            pane.Header.UpdateResources(mode, history, now);
            if (pane.PinnedResourceHistory is { } pin)
            {
                pin.IsVisible = showTerminalPins;
                if (showTerminalPins) pane.UpdatePinnedResourceHistory(history, now);
            }
        }

        IReadOnlyList<TerminalResourceSample> Update(PaneFooter footer, SessionController owner, Guid? pane)
        {
            footer.ShowResourceGraphs = settings.Current.ShowResourceGraphs;
            var history = tabCpu.History(ScreenCpuTarget(owner.Current?.Id, pane).Key);
            footer.UpdateMetrics(history, now, history.Count == 0 ? null : history[^1].PeakJobMemoryBytes);
            return history;
        }
    }


    private void RefreshInputPreferences(DesktopPreferences preferences)
    {
        bindings = ShortcutSelection.From(preferences);
        var input = TerminalInputOptions.From(bindings, preferences);
        terminal.SetInputPreferences(input);
        foreach (var pane in panes.Values)
            pane.Terminal.SetInputPreferences(input);
        refreshCommandFinder?.Invoke();
        ShowShortcutHints();
        ShowWaitingAgents();
        RefreshSettingsView();
    }

    private void LoadDesktopPreferences()
    {
        var saved = settings.Load();
        appearancePreferences = saved;
        themeSelection.Follow(TerminalTheme.All.Single(theme => theme.Name == saved.Theme));
        defaultShell = saved.Shell;
        preferredDomain = saved.Domain;
        bindings = ShortcutSelection.From(saved);
        ShowShortcutHints();
        ShowPreferenceNotice();
    }

    private void ShowPreferenceNotice()
    {
        if (settings.Notice is { } warning) Notify(warning, NoticeSeverity.Warning);
    }

    // Every open window follows the preferences that any of them saves.
    private void FollowPreferences()
    {
        Opened += (_, _) =>
        {
            PreferenceBroadcast.Shared.Saved -= ApplyPreferences;
            PreferenceBroadcast.Shared.Saved += ApplyPreferences;
        };
        Closed += (_, _) => PreferenceBroadcast.Shared.Saved -= ApplyPreferences;
    }

    private void ApplyPreferences(DesktopPreferences committed)
    {
        if (closing) return;
        appearancePreferences = committed;
        settings.AcceptAppearance(committed);
        defaultShell = committed.Shell;
        preferredDomain = committed.Domain;
        themeSelection.Follow(TerminalTheme.All.Single(theme => theme.Name == committed.Theme));
        // An open theme preview keeps what it shows.
        ApplyTheme(themeSelection.Previewing ? terminal.ColorTheme : committedTheme);
        RefreshTerminalStyle(controller.Current?.Id);
        foreach (var pane in panes.Values)
            pane.SetFontSize(settings.TerminalFontSize, isOverride: false);
        RefreshInputPreferences(committed);
        RefreshFooters(true);
        RefreshScreenLaunchFeedback();
    }

    private void CommitDesktopPreferences(Func<DesktopPreferences, DesktopPreferences> update)
    {
        if (closing) return;
        if (settings.Commit(update) is { } committed) PreferenceBroadcast.Shared.Publish(committed);
        else ShowSaveFailure();
    }

    /// <summary>Saves what the person just set in Settings.</summary>
    private void SaveSetting(SettingsTarget target, object? value)
    {
        if (closing) return;
        if (!settings.Save(target, value))
        {
            ShowSaveFailure();
            return;
        }
        // A theme chosen in Settings is meant to be seen here too.
        if (target.FieldId == "appearance.theme" && themeSelection.Own is not null)
        {
            themeSelection.Commit(null);
            MarkMainSnapshotDirty();
        }
        PreferenceBroadcast.Shared.Publish(settings.Current);
        if (Announce(target, value) is { } done) Notify(done, NoticeSeverity.Success);
    }

    // A setting whose new value is easy to miss says that it was set.
    private string? Announce(SettingsTarget target, object? value) => target.FieldId switch
    {
        "appearance.theme" => $"Theme saved · {settings.Current.Theme}",
        "sessions.shell" => value is string shell
            ? $"Default shell set to {ShellChoiceName(shell)}." : "Default shell set to Automatic.",
        "sessions.domain" => $"Limit group for new terminals set to {LimitGroups.Label(value as string)}.",
        "sessions.customShell" => value is CustomShellSettings custom
            ? $"Custom shell set to {custom.FileName}." : "Custom shell removed.",
        _ => null
    };

    // One confirmation, one save.
    private async Task ResetSettingsPageAsync(string page)
    {
        if (SettingsPageReset.For(page) is not { } reset ||
            !await ConfirmAsync(reset.Title, reset.Message, "Reset", ConfirmationKind.Neutral, WorkspaceIcon.Reset) ||
            closing)
            return;
        if (settings.Commit(reset.Patch) is not { } committed)
        {
            ShowSaveFailure();
            return;
        }
        var savedStartup = true;
        if (reset.ResetsStartup)
        {
            try { SetStartup(true); }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException)
            {
                savedStartup = false;
                Notify("Page reset. The startup choice could not be saved.", NoticeSeverity.Failure);
            }
        }
        if (reset.ResetsTheme && themeSelection.Own is not null)
        {
            themeSelection.Commit(null);
            MarkMainSnapshotDirty();
        }
        settingsView?.ForgetShown();
        PreferenceBroadcast.Shared.Publish(committed);
        if (savedStartup) Notify("Page settings reset and saved.", NoticeSeverity.Success);
    }

    // Every control shows the stored value again.
    private void ShowSaveFailure()
    {
        if (settings.Notice is { } reason) Notify(reason, NoticeSeverity.Failure);
        settingsView?.ForgetShown();
        RefreshSettingsView();
    }

    private SettingsView BuildSettingsView()
    {
        var view = new SettingsView(ThemeBackground, Text, Muted, Accent, ThemeBorder, ThemeAlert,
            () => StartupEnabled, SetStartup, message => Notify(message, NoticeSeverity.Failure));
        view.EditDomainLimits += () => _ = UiCommand.RunAsync(EditDomainLimitsAsync, "Edit group limits");
        view.FollowSettingsTheme += () => CommitTheme(null);
        settingsView = view;
        ConfigureSettingsChoices(view);
        view.AgentAccounts.Dialogs = AgentDialogs.For(this, () => DialogTheme);
        view.AgentAccounts.FollowAlertColors(ThemeWarning, ThemeAlert);
        view.AgentProfilesChanged += () => _ = AgentAccounts.Shared.ReloadAsync();
        view.FieldEdited += SaveSetting;
        view.ResetRequested += page => _ = UiCommand.RunAsync(() => ResetSettingsPageAsync(page), "Reset settings");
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
        if (!CanNavigateSettingsTarget(target)) return;
        if (await OpenSettingsAsync() && tools.Current == "Settings" && CanNavigateSettingsTarget(target))
            settingsView?.NavigateTo(target);
    }
}
