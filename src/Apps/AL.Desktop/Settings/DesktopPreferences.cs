using System.Text.Json.Serialization;
using Avalonia.Input;

namespace AL.Desktop;

internal sealed record DesktopPreferences(
    [property: JsonRequired] int Version,
    string Theme,
    string? Shell,
    string? Domain,
    [property: JsonRequired] Key? CommandsShortcut,
    [property: JsonRequired] Key? PaletteShortcut,
    bool CtrlWheelZoom = true,
    Key? ZoomInShortcut = Key.OemPlus,
    Key? ZoomOutShortcut = Key.OemMinus,
    Key? ZoomResetShortcut = Key.D0,
    Key? SplitRightShortcut = null,
    Key? SplitDownShortcut = null,
    Key? NewSessionShortcut = null,
    Key? ScrollBottomShortcut = null,
    int DefaultTerminalCpuBasisPoints = AL.Session.Contracts.TerminalResourceSnapshot.DefaultCpuBasisPoints,
    ResourceHeaderMode ResourceHeader = ResourceHeaderMode.ValuesAndCharts,
    // A parameter: the generated JSON reader would give a missing init property no default.
    FooterItems HiddenFooter = FooterItems.Cpu | FooterItems.Memory,
    Key? NextWaitingShortcut = Key.A,
    Key? AgentHistoryShortcut = Key.Y)
{
    public bool ShowResourceGraphs { get; init; }
    /// <summary>Null keeps the built-in size.</summary>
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
    /// <summary>New shells run the user's own startup files, when the host supports it.</summary>
    public bool LoadShellProfile { get; init; }
    public CustomShellSettings? CustomShell { get; init; }
    /// <summary>Flashes the taskbar when an agent needs attention. Missing or null means on.</summary>
    public bool? FlashOnAgentAttention { get; init; }
    /// <summary>The person asked not to be told again that terminals keep running after the last window closes.</summary>
    public bool SilenceRunningNotice { get; init; }

    internal static DesktopPreferences Default { get; } = new(1, "Carbon", null, null, Key.Space, Key.P);
    internal static IReadOnlyList<Key?> ShortcutKeys { get; } = Array.AsReadOnly<Key?>(
        [Key.Space, Key.P, Key.A, Key.K, null, Key.B, Key.D, Key.E, Key.G, Key.J, Key.L, Key.M, Key.U, Key.Y, Key.Z,
         Key.OemPlus, Key.OemMinus, Key.D0, Key.Left, Key.Right, Key.Up, Key.Down, Key.Enter]);

    internal DesktopPreferences WithFooterVisibility(FooterItems field, bool visible)
    {
        if (field is not (FooterItems.Folder or FooterItems.Git or FooterItems.Cpu or FooterItems.Memory))
            throw new ArgumentOutOfRangeException(nameof(field));
        return this with { HiddenFooter = visible ? HiddenFooter & ~field : HiddenFooter | field };
    }

    internal bool IsValid() =>
        ResourceHeader is >= ResourceHeaderMode.Off and <= ResourceHeaderMode.ValuesAndCharts &&
        Version == Default.Version && (HiddenFooter & ~FooterItems.All) == 0 && TerminalTheme.All.Any(theme => theme.Name == Theme) &&
        DefaultTerminalCpuBasisPoints is >= 1 and <= AL.Session.Contracts.TerminalResourceSnapshot.CpuPolicyMaxBasisPoints &&
        IsOptionalId(Shell) && IsOptionalId(Domain) &&
        IsOptionalId(UiFamily) && IsOptionalId(TerminalFamily) &&
        (TerminalFontSize is null || FontChoices.Contains(TerminalFontSize.Value)) &&
        ShortcutSelection.From(this).IsValid && CustomShell?.IsValid() != false;

    private static bool IsOptionalId(string? value) => value is null ||
        value.Length is > 0 and <= 128 && !string.IsNullOrWhiteSpace(value) && !value.Any(char.IsControl);
}
