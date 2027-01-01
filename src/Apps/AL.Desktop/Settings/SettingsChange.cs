namespace AL.Desktop;

/// <summary>
/// The change that one field makes to the latest stored preferences, even when two windows save one after another.
/// </summary>
internal static class SettingsChange
{
    internal static Func<DesktopPreferences, DesktopPreferences> For(string field, object? value) => field switch
    {
        "appearance.theme" => Theme(value),
        "appearance.uiFont" => p => p with { UiFamily = (string?)value },
        "appearance.terminalFont" => p => p with { TerminalFamily = (string?)value },
        "appearance.effects" => p => p with { ReducedEffects = (bool?)value },
        // "Use the theme's fonts" sets both fonts with one save.
        "appearance.themeFonts" => p => p with { UiFamily = null, TerminalFamily = null },
        "terminal.textSize" => p => p with { TerminalFontSize = (int?)value },
        "sessions.limits" when value is AL.Session.Contracts.TerminalJobLimits limits =>
            p => p with { DefaultLimits = limits },
        "sessions.shell" => p => p with { Shell = (string?)value },
        "sessions.domain" => p => p with { Domain = (string?)value },
        "sessions.customShell" => p => p with { CustomShell = (CustomShellSettings?)value },
        "sessions.shellProfile" when value is bool load => p => p with { LoadShellProfile = load },
        "terminal.agentAttention" when value is bool flash => p => p with { FlashOnAgentAttention = flash ? null : false },
        "keyboard.shortcut" when value is ShortcutEdit edit => edit.Apply,
        "keyboard.ctrlWheelZoom" when value is bool enabled => p => p with { CtrlWheelZoom = enabled },
        "terminal.copyOnSelect" when value is bool copy => p => p with { CopyOnSelect = copy },
        "terminal.rightClickPaste" when value is bool paste => p => p with { RightClickPaste = paste },
        "terminal.cursorShape" when value is CursorShape shape => p => p with { CursorShape = shape },
        "terminal.cursorBlink" when value is bool blink => p => p with { CursorBlink = blink },
        "terminal.bell" when value is BellAction bell => p => p with { Bell = bell },
        "terminal.scrollback" when value is int lines => p => p with
        {
            ScrollbackLines = lines == AL.Session.Contracts.TerminalHistoryPage.Capacity ? null : lines
        },
        "terminal.footer.folder" => Footer(FooterItems.Folder, value),
        "terminal.footer.gitBranch" => Footer(FooterItems.Git, value),
        "terminal.footer.cpu" => Footer(FooterItems.Cpu, value),
        "terminal.footer.memory" => Footer(FooterItems.Memory, value),
        "terminal.footer.graphs" when value is bool graphs => p => p with { ShowResourceGraphs = graphs },
        "terminal.header.resources" when value is ResourceHeaderMode mode => p => p with { ResourceHeader = mode },
        _ when value is bool show && FeatureOption.All.FirstOrDefault(item => item.FieldId == field) is { } option =>
            p => p with { Features = p.Features.With(option.Feature, show) },
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, "Unknown settings edit.")
    };

    private static Func<DesktopPreferences, DesktopPreferences> Theme(object? value)
    {
        var name = value is TerminalTheme theme ? theme.Name : value as string;
        if (!TerminalTheme.All.Any(item => item.Name == name)) throw new ArgumentException("Unknown theme.", nameof(value));
        return p => p with { Theme = name! };
    }

    private static Func<DesktopPreferences, DesktopPreferences> Footer(FooterItems field, object? value)
    {
        if (value is not bool visible) throw new ArgumentException("Expected footer visibility.", nameof(value));
        return p => p.WithFooterVisibility(field, visible);
    }
}
