namespace AL.Desktop;

internal sealed record SettingsPresentation(string Theme, string DefaultTheme, string Shell, string Domain,
    string Shortcuts, string? Notice, FooterItems HiddenFooter,
    string KeyboardIndex = "", int TerminalFontSize = TerminalMetrics.DefaultFontSize);

// Failed saves keep the last confirmed settings. Font and footer defaults propagate to other windows.
internal sealed class SettingsPresenter(Func<DesktopPreferencesStore> open)
{
    private DesktopPreferencesStore? preferenceStore;
    internal string? Notice { get; private set; }
    internal string PreferredTheme { get; private set; } = DesktopPreferences.Default.Theme;
    internal FooterItems HiddenFooter { get; private set; }
    internal int TerminalFontSize { get; private set; } = TerminalMetrics.DefaultFontSize;

    internal void AcceptTerminalFont(int? size) => TerminalFontSize = size ?? TerminalMetrics.DefaultFontSize;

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

        PreferredTheme = saved.Theme;
        HiddenFooter = saved.HiddenFooter;
        AcceptTerminalFont(saved.TerminalFontSize);
        return saved;
    }

    internal DesktopPreferences? Commit(Func<DesktopPreferences, DesktopPreferences> update)
    {
        try
        {
            preferenceStore ??= open();
            var committed = preferenceStore.Update(update);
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

    internal bool MakeDefault(string name)
    {
        if (Commit(current => current with { Theme = name }) is not { } committed) return false;
        PreferredTheme = committed.Theme;
        return true;
    }

    internal FooterItems? ChangeFooter(FooterItems field, bool visible)
    {
        if (Commit(saved => saved.WithFooterVisibility(field, visible)) is not { } committed) return null;
        HiddenFooter = committed.HiddenFooter;
        return HiddenFooter;
    }

    internal void AcceptFooter(FooterItems value) => HiddenFooter = value;

    internal SettingsPresentation Present(TerminalTheme current, string? shell, string? domain,
        string commandsShortcut, string paletteShortcut, IReadOnlyList<string> availableShells)
    {
        var unavailable = shell is not null && availableShells.Count > 0 &&
            !availableShells.Contains(shell, StringComparer.OrdinalIgnoreCase);
        return new(current.Name, PreferredTheme, shell is null ? "Automatic" : unavailable ? $"{shell} (unavailable)" : shell,
            domain ?? "Automatic (local)", $"{commandsShortcut} / {paletteShortcut}", Notice, HiddenFooter,
            TerminalFontSize: TerminalFontSize);
    }
}
