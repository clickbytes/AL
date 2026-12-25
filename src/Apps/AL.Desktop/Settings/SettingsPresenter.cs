namespace AL.Desktop;

/// <param name="Theme">The theme of this window.</param>
/// <param name="SettingsTheme">The stored theme, which every window without its own theme uses.</param>
internal sealed record SettingsPresentation(string Theme, string SettingsTheme, bool HasOwnTheme,
    string Shortcuts, string? Notice, FooterItems HiddenFooter,
    string KeyboardIndex = "", int TerminalFontSize = TerminalMetrics.DefaultFontSize,
    string? UiFamily = null, string? TerminalFamily = null, bool? ReducedEffects = null,
    bool CtrlWheelZoom = true,
    int DefaultTerminalCpuBasisPoints = AL.Session.Contracts.TerminalResourceSnapshot.DefaultCpuBasisPoints, bool ShowResourceGraphs = false,
    ResourceHeaderMode ResourceHeader = ResourceHeaderMode.ValuesAndCharts, bool LoadShellProfile = false,
    string CustomShellPath = "", string CustomShellArguments = "", bool FlashOnAgentAttention = true,
    string? Domain = null, bool CopyOnSelect = false, bool RightClickPaste = false,
    CursorShape CursorShape = CursorShape.Bar, bool CursorBlink = false, BellAction Bell = BellAction.MarkTheTab,
    int ScrollbackLines = AL.Session.Contracts.TerminalHistoryPage.Capacity);

// Failed saves keep the last confirmed settings.
internal sealed class SettingsPresenter(Func<DesktopPreferencesStore> open)
{
    private DesktopPreferencesStore? preferenceStore;
    internal string? Notice { get; private set; }
    internal FooterItems HiddenFooter => Current.HiddenFooter;
    internal int TerminalFontSize => Current.TerminalFontSize ?? TerminalMetrics.DefaultFontSize;
    internal DesktopPreferences Current { get; private set; } = DesktopPreferences.Default;

    // Preferences that another window has saved: an earlier failure of this one is over.
    internal void AcceptAppearance(DesktopPreferences preferences)
    {
        Current = preferences;
        Notice = null;
    }

    internal ShortcutSelection? ReadShortcuts()
    {
        try
        {
            preferenceStore ??= open();
            var (saved, message) = preferenceStore.Read();
            Notice = message;
            return message is null ? ShortcutSelection.From(saved) : null;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Notice = "Keyboard shortcuts could not be read. Existing settings are unchanged.";
            return null;
        }
    }

    internal DesktopPreferences Load()
    {
        var saved = DesktopPreferences.Default;
        try
        {
            preferenceStore = open();
            (saved, Notice) = preferenceStore.Read();
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Notice = "Desktop preferences could not be read. Using defaults.";
        }

        Current = saved;
        return saved;
    }

    internal bool Save(SettingsTarget target, object? value)
    {
        if (target.FieldId is not { } field) throw new ArgumentException("Expected a field target.", nameof(target));
        return Commit(SettingsChange.For(field, value)) is not null;
    }

    internal DesktopPreferences? Commit(Func<DesktopPreferences, DesktopPreferences> update)
    {
        try
        {
            preferenceStore ??= open();
            var committed = preferenceStore.Update(update);
            Current = committed;
            Notice = null;
            return committed;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Notice = failure is InvalidOperationException ? failure.Message :
                "Desktop preferences could not be saved. Existing settings are unchanged.";
            return null;
        }
    }

    internal SettingsPresentation Present(TerminalTheme current, bool ownTheme, string commandsShortcut,
        string paletteShortcut)
    {
        var stored = Current;
        return new(current.Name, stored.Theme, ownTheme, $"{commandsShortcut} / {paletteShortcut}", Notice,
            stored.HiddenFooter, TerminalFontSize: TerminalFontSize,
            UiFamily: stored.UiFamily, TerminalFamily: stored.TerminalFamily, ReducedEffects: stored.ReducedEffects,
            CtrlWheelZoom: stored.CtrlWheelZoom,
            DefaultTerminalCpuBasisPoints: stored.DefaultTerminalCpuBasisPoints,
            ShowResourceGraphs: stored.ShowResourceGraphs,
            ResourceHeader: stored.ResourceHeader, LoadShellProfile: stored.LoadShellProfile,
            CustomShellPath: stored.CustomShell?.ExecutablePath ?? "",
            CustomShellArguments: string.Join('\n', stored.CustomShell?.Arguments ?? []),
            FlashOnAgentAttention: stored.FlashOnAgentAttention != false, Domain: stored.Domain,
            CopyOnSelect: stored.CopyOnSelect, RightClickPaste: stored.RightClickPaste,
            CursorShape: stored.CursorShape, CursorBlink: stored.CursorBlink, Bell: stored.Bell,
            ScrollbackLines: stored.ScrollbackLines ?? AL.Session.Contracts.TerminalHistoryPage.Capacity);
    }
}
