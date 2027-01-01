namespace AL.Desktop;

/// <summary>What a person chose over the theme. Null follows the theme.</summary>
internal sealed record AppearanceChoices(string? UiFamily, string? TerminalFamily, bool? ReducedEffects);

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
    internal static ResolvedAppearance Resolve(TerminalTheme theme, AppearanceChoices choices,
        IReadOnlySet<string> installedUiFamilies, IReadOnlySet<string> installedTerminalFamilies)
    {
        ArgumentNullException.ThrowIfNull(theme);
        ArgumentNullException.ThrowIfNull(choices);
        ArgumentNullException.ThrowIfNull(installedUiFamilies);
        ArgumentNullException.ThrowIfNull(installedTerminalFamilies);
        var roles = theme.Roles;
        return new(roles,
            ResolveFamily(choices.UiFamily, roles.DefaultUiFamily, installedUiFamilies),
            ResolveFamily(choices.TerminalFamily, roles.DefaultTerminalFamily, installedTerminalFamilies),
            choices.UiFamily, choices.TerminalFamily, choices.ReducedEffects,
            theme.Name == "Contrast" || (choices.ReducedEffects ?? false));
    }

    private static string ResolveFamily(string? explicitChoice, string themeDefault, IReadOnlySet<string> installed)
    {
        static string? Match(string? requested, IReadOnlySet<string> families) => requested is null
            ? null : families.FirstOrDefault(name => string.Equals(name, requested, StringComparison.OrdinalIgnoreCase));

        return Match(explicitChoice, installed) ?? Match(themeDefault, installed) ??
            installed.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).FirstOrDefault() ?? themeDefault;
    }
}
