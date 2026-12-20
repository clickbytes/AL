namespace AL.Desktop;

internal sealed record ResolvedAppearance(
    ThemeRoles Roles,
    string UiFamily,
    string TerminalFamily,
    string? UiFamilyOverride,
    string? TerminalFamilyOverride,
    bool? ReducedEffectsOverride,
    bool ReducedEffects);

internal static class AppearanceResolver
{
    internal static ResolvedAppearance Resolve(TerminalTheme theme, DesktopPreferences preferences,
        IReadOnlySet<string> installedUiFamilies, IReadOnlySet<string> installedTerminalFamilies)
    {
        ArgumentNullException.ThrowIfNull(theme);
        ArgumentNullException.ThrowIfNull(preferences);
        ArgumentNullException.ThrowIfNull(installedUiFamilies);
        ArgumentNullException.ThrowIfNull(installedTerminalFamilies);
        var roles = theme.Roles;
        return new(roles,
            ResolveFamily(preferences.UiFamily, roles.DefaultUiFamily, installedUiFamilies),
            ResolveFamily(preferences.TerminalFamily, roles.DefaultTerminalFamily, installedTerminalFamilies),
            preferences.UiFamily, preferences.TerminalFamily, preferences.ReducedEffects,
            theme.Name == "Contrast" || (preferences.ReducedEffects ?? false));
    }

    private static string ResolveFamily(string? explicitChoice, string themeDefault, IReadOnlySet<string> installed)
    {
        static string? Match(string? requested, IReadOnlySet<string> families) => requested is null
            ? null : families.FirstOrDefault(name => string.Equals(name, requested, StringComparison.OrdinalIgnoreCase));

        return Match(explicitChoice, installed) ?? Match(themeDefault, installed) ??
            installed.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).FirstOrDefault() ?? themeDefault;
    }
}
