using System.Text.Json.Serialization;
using Avalonia.Input;

namespace AL.Desktop;

internal sealed record DesktopPreferences(
    [property: JsonRequired] int Version,
    string Theme,
    string? Shell,
    string? Domain,
    [property: JsonRequired] Key? CommandsShortcut,
    [property: JsonRequired] Key? PaletteShortcut)
{
    public FooterItems HiddenFooter { get; init; }

    internal static DesktopPreferences Default { get; } = new(1, "Carbon", null, null, Key.Space, Key.P);
    internal static IReadOnlyList<Key?> ShortcutKeys { get; } = Array.AsReadOnly<Key?>([Key.Space, Key.P, Key.A, Key.K, null]);

    internal DesktopPreferences WithFooterVisibility(FooterItems field, bool visible)
    {
        if (field is not (FooterItems.Folder or FooterItems.Git or FooterItems.Cpu or FooterItems.Memory))
            throw new ArgumentOutOfRangeException(nameof(field));
        return this with { HiddenFooter = visible ? HiddenFooter & ~field : HiddenFooter | field };
    }

    internal bool IsValid() =>
        Version == Default.Version && (HiddenFooter & ~FooterItems.All) == 0 && TerminalTheme.All.Any(theme => theme.Name == Theme) &&
        IsOptionalId(Shell) && IsOptionalId(Domain) &&
        ShortcutKeys.Contains(CommandsShortcut) && ShortcutKeys.Contains(PaletteShortcut) &&
        (CommandsShortcut is null || CommandsShortcut != PaletteShortcut);

    private static bool IsOptionalId(string? value) => value is null ||
        value.Length is > 0 and <= 128 && !string.IsNullOrWhiteSpace(value) && !value.Any(char.IsControl);
}
