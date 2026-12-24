using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private readonly SettingsPresenter settings = new(DesktopPreferencesStore.Open);
    private SettingsView? settingsView;
    private FooterItems hiddenFooter => settings.Current.ResourceHeader == ResourceHeaderMode.Off
        ? settings.HiddenFooter
        : settings.HiddenFooter | FooterItems.Cpu | FooterItems.Memory;

    private IEnumerable<TerminalWindow> PreferenceWindows() =>
        Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime
            ? lifetime.Windows.OfType<TerminalWindow>().Append(this).Distinct().ToArray()
            : [this];

    private void RefreshFooters(bool sample)
    {
        primaryFooter.OpenMetric = (anchor, memory) =>
        {
            if (PrimaryViewId is Guid id) OpenFooterMetric(id, anchor, memory);
        };
        primaryFooter.Update(controller, hiddenFooter, sample);
        foreach (var pane in panes.Values)
        {
            pane.Footer.OpenMetric = (anchor, memory) => OpenFooterMetric(pane.PaneId, anchor, memory);
            pane.Footer.Update(pane.Controller, hiddenFooter, sample);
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
        terminal.SetInputPreferences(bindings, preferences.CtrlWheelZoom);
        foreach (var pane in panes.Values)
            pane.Terminal.SetInputPreferences(bindings, preferences.CtrlWheelZoom);
        refreshCommandFinder?.Invoke();
        ShowWaitingAgents();
        RefreshSettingsView();
    }

    private void LoadDesktopPreferences()
    {
        var saved = settings.Load();
        appearancePreferences = saved;
        themeSelection.Commit(TerminalTheme.All.Single(theme => theme.Name == saved.Theme));
        defaultShell = saved.Shell;
        preferredDomain = saved.Domain;
        bindings = ShortcutSelection.From(saved);
        ShowPreferenceNotice();
    }

    private void ShowPreferenceNotice()
    {
        if (settings.Notice is { } warning) Notify(warning, NoticeSeverity.Warning);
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
        var view = new SettingsView(ThemeBackground, Text, Muted, Accent, ThemeBorder,
            () => StartupEnabled, SetStartup, message => Notify(message, NoticeSeverity.Failure));
        view.ChooseDefaultShell += async () => { await ChooseDefaultShellAsync(); RefreshSettingsView(); };
        view.ChooseCustomShell += () => ChooseCustomShellAsync(suggested: null);
        view.UseAsCustomShell += ChooseCustomShellAsync;
        view.ChooseAdmissionDomain += async () => { await ChooseDomainAsync(); RefreshSettingsView(); };
        view.ChooseShortcuts += async () => { await ChooseAlcShortcutsAsync(); RefreshSettingsView(); };
        settingsView = view;
        view.AgentAccounts.Dialogs = AgentDialogs.For(this, () => DialogTheme);
        view.AgentAccounts.FollowAlertColors(ThemeWarning, ThemeAlert);
        view.AgentProfilesChanged += () => _ = AgentAccounts.Shared.ReloadAsync();
        view.FieldEdited += (target, value) =>
        {
            settings.StageField(target, value);
            RefreshSettingsView();
        };
        view.ApplyRequested += ApplySettingsDraft;
        view.DiscardRequested += () => { settings.DiscardDraft(); RefreshSettingsView(); };
        tools.CanLeaveAsync = ConfirmSettingsNavigationAsync;
        RefreshSettingsView();
        return view;
    }

    private async Task<bool> ConfirmSettingsNavigationAsync(string current)
    {
        if (current != "Settings" || !settings.HasPendingChanges) return true;
        switch (await SettingsLeaveDialog.ShowAsync(this))
        {
            case SettingsLeaveChoice.Apply: return ApplySettingsDraft();
            case SettingsLeaveChoice.Discard:
                settingsView?.DiscardPendingChanges();
                return true;
            default: return false;
        }
    }

    private bool ApplySettingsDraft()
    {
        if (closing) return false;
        var globalChanges = settings.HasPreferenceChanges;
        if (!settings.ApplyDraft())
        {
            ShowPreferenceNotice();
            RefreshSettingsView();
            return false;
        }
        var committed = settings.Current;
        var theme = TerminalTheme.All.Single(item => item.Name == settings.WindowTheme);
        if (!globalChanges)
        {
            CommitTheme(theme);
            RefreshSettingsView();
            return true;
        }
        foreach (var window in PreferenceWindows())
        {
            if (window.closing) continue;
            window.appearancePreferences = committed;
            window.RefreshInputPreferences(committed);
            window.settings.AcceptAppearance(committed);
            if (window == this) window.themeSelection.Commit(theme);
            window.ApplyTheme(window.committedTheme);
            window.RefreshTerminalStyle(window.controller.Current?.Id);
            foreach (var pane in window.panes.Values)
                pane.SetFontSize(window.settings.TerminalFontSize, isOverride: false);
            window.RefreshFooters(true);
            window.RefreshSettingsView();
        }
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime)
            foreach (var paneWindow in lifetime.Windows.OfType<PaneWorkspaceWindow>().ToArray())
                paneWindow.UpdateAppearance(committed);
        return true;
    }

    private void RefreshSettingsView()
    {
        if (closing || settingsView is null) return;
        settingsView.Render(settings.Present(committedTheme, defaultShell, preferredDomain, AlcShortcutText,
            PaletteShortcutText, controller.Connected ? OfferedShells : []) with { KeyboardIndex = KeyboardCatalog.Describe(bindings) });
    }

    private Task<bool> OpenSettingsAsync() => tools.OpenAsync("Settings");

    private async Task OpenSettingsTargetAsync(SettingsTarget target)
    {
        if (!CanNavigateSettingsTarget(target)) return;
        if (await OpenSettingsAsync() && tools.Current == "Settings" && CanNavigateSettingsTarget(target))
            settingsView?.NavigateTo(target);
    }
}
