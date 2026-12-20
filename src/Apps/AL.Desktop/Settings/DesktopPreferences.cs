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
    // Missing or null keeps the historical 15 DIP default in v1 files.
    public int? TerminalFontSize { get; init; }
    public string? UiFamily { get; init; }
    public string? TerminalFamily { get; init; }
    public bool? ReducedEffects { get; init; }
    internal static IReadOnlyList<int> FontChoices { get; } = Array.AsReadOnly<int>([12, 14, 16, 18, 20]);
    public Key? FocusLeft { get; init; }
    public Key? FocusRight { get; init; }
    public Key? FocusUp { get; init; }
    public Key? FocusDown { get; init; }
    public Key? ZoomPane { get; init; }
    public Key? EqualizePanes { get; init; }

    internal static DesktopPreferences Default { get; } = new(1, "Carbon", null, null, Key.Space, Key.P);
    internal static IReadOnlyList<Key?> ShortcutKeys { get; } = Array.AsReadOnly<Key?>(
        [Key.Space, Key.P, Key.A, Key.K, null, Key.B, Key.D, Key.E, Key.G, Key.J, Key.L, Key.M, Key.U, Key.Y, Key.Z]);

    internal DesktopPreferences WithFooterVisibility(FooterItems field, bool visible)
    {
        if (field is not (FooterItems.Folder or FooterItems.Git or FooterItems.Cpu or FooterItems.Memory))
            throw new ArgumentOutOfRangeException(nameof(field));
        return this with { HiddenFooter = visible ? HiddenFooter & ~field : HiddenFooter | field };
    }

    internal bool IsValid() =>
        Version == Default.Version && (HiddenFooter & ~FooterItems.All) == 0 && TerminalTheme.All.Any(theme => theme.Name == Theme) &&
        IsOptionalId(Shell) && IsOptionalId(Domain) &&
        IsOptionalId(UiFamily) && IsOptionalId(TerminalFamily) &&
        (TerminalFontSize is null || FontChoices.Contains(TerminalFontSize.Value)) &&
        ShortcutSelection.From(this).IsValid;

    private static bool IsOptionalId(string? value) => value is null ||
        value.Length is > 0 and <= 128 && !string.IsNullOrWhiteSpace(value) && !value.Any(char.IsControl);
}
