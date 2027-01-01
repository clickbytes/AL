using System.Text.Json.Serialization;
using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed record DesktopPreferences(
    [property: JsonRequired] int Version,
    string Theme,
    string? Shell,
    string? Domain,
    bool CtrlWheelZoom = true,
    TerminalJobLimits DefaultLimits = null!,
    ResourceHeaderMode ResourceHeader = ResourceHeaderMode.ValuesAndCharts,
    // Parameters: the generated JSON reader would give a missing init property no default.
    FooterItems HiddenFooter = FooterItems.Cpu | FooterItems.Memory,
    bool LoadShellProfile = true)
{
    /// <summary>The limits of new shell terminals. A file without them means none.</summary>
    public TerminalJobLimits DefaultLimits { get; init; } = DefaultLimits ?? TerminalJobLimits.None;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public DesktopFeatures Features { get; init; }
    internal bool IsEnabled(DesktopFeature feature) => Features.IsEnabled(feature);
    public bool ShowResourceGraphs { get; init; }
    public bool CopyOnSelect { get; init; }
    public bool RightClickPaste { get; init; }
    /// <summary>The cursor until a program asks for another one.</summary>
    public CursorShape CursorShape { get; init; }
    public bool CursorBlink { get; init; }
    public BellAction Bell { get; init; }
    /// <summary>The lines a new terminal keeps above its screen. Null keeps the most.</summary>
    public int? ScrollbackLines { get; init; }
    /// <summary>Null keeps the built-in size.</summary>
    public int? TerminalFontSize { get; init; }
    public string? UiFamily { get; init; }
    public string? TerminalFamily { get; init; }
    public bool? ReducedEffects { get; init; }
    internal AppearanceChoices Appearance => new(UiFamily, TerminalFamily, ReducedEffects);
    internal static IReadOnlyList<int> FontChoices { get; } = Array.AsReadOnly<int>([12, 14, 16, 18, 20]);
    /// <summary>
    /// Only the changed shortcuts: the key of an action of the catalog and its chord, or "" when disabled.
    /// </summary>
    public Dictionary<string, string>? Shortcuts { get; init; }
    public CustomShellSettings? CustomShell { get; init; }
    /// <summary>Flashes the taskbar when an agent needs attention. Missing or null means on.</summary>
    public bool? FlashOnAgentAttention { get; init; }
    /// <summary>The person asked not to be told again that terminals keep running after the last window closes.</summary>
    public bool SilenceRunningNotice { get; init; }

    internal static DesktopPreferences Default { get; } = new(1, "Carbon", null, null);
    internal DesktopPreferences WithFooterVisibility(FooterItems field, bool visible)
    {
        if (field is not (FooterItems.Folder or FooterItems.Git or FooterItems.Cpu or FooterItems.Memory))
            throw new ArgumentOutOfRangeException(nameof(field));
        return this with { HiddenFooter = visible ? HiddenFooter & ~field : HiddenFooter | field };
    }

    internal bool IsValid() =>
        ResourceHeader is >= ResourceHeaderMode.Off and <= ResourceHeaderMode.ValuesAndCharts &&
        Version == Default.Version && (HiddenFooter & ~FooterItems.All) == 0 && TerminalTheme.All.Any(theme => theme.Name == Theme) &&
        DefaultLimits.IsValid() && Features.IsValid &&
        IsOptionalId(Shell) && IsOptionalId(Domain) &&
        IsOptionalId(UiFamily) && IsOptionalId(TerminalFamily) &&
        (TerminalFontSize is null || FontChoices.Contains(TerminalFontSize.Value)) &&
        Enum.IsDefined(CursorShape) && Enum.IsDefined(Bell) &&
        (ScrollbackLines is null || AL.Session.Contracts.TerminalHistoryPage.IsScrollback(ScrollbackLines.Value)) &&
        ShortcutSelection.CanRead(Shortcuts) && ShortcutSelection.From(this).IsValid && CustomShell?.IsValid() != false;

    private static bool IsOptionalId(string? value) => value is null ||
        value.Length is > 0 and <= 128 && !string.IsNullOrWhiteSpace(value) && !value.Any(char.IsControl);
}
