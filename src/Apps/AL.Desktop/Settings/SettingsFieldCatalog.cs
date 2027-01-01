namespace AL.Desktop;

internal static class SettingsFieldCatalog
{
    internal sealed record Entry(string Label, string Breadcrumb, string Aliases, SettingsTarget Target, string CommandId);

    internal static IReadOnlyList<Entry> Catalog { get; } = Array.AsReadOnly<Entry>(
    [
        new("Theme", "Appearance", "color palette dark light", new("appearance", "appearance.theme"), "settings.theme"),
        new("Interface font", "Appearance", "ui family text font", new("appearance", "appearance.uiFont"), "settings.ui-font"),
        new("Terminal font", "Appearance", "monospace family console font", new("appearance", "appearance.terminalFont"), "settings.terminal-font"),
        new("Terminal text size", "Appearance", "terminal font size DIP", new("appearance", "terminal.textSize"), "settings.text-size"),
        new("Use the theme's fonts", "Appearance", "theme defaults font", new("appearance", "appearance.themeFonts"), "settings.theme-fonts"),
        new("Shadows and fades", "Appearance", "effects reduced motion transparency contrast",
            new("appearance", "appearance.effects"), "settings.effects"),
        new("Footer folder", "Terminal", "path directory location", new("terminal", "terminal.footer.folder"), "settings.footer.folder"),
        new("Footer Git branch", "Terminal", "git branch version control", new("terminal", "terminal.footer.gitBranch"), "settings.footer.git-branch"),
        new("Footer processor use", "Terminal", "cpu usage", new("terminal", "terminal.footer.cpu"), "settings.footer.cpu"),
        new("Footer memory use", "Terminal", "ram usage", new("terminal", "terminal.footer.memory"), "settings.footer.memory"),
        new("Small graphs beside processor and memory", "Terminal", "footer resource graphs cpu sparkline history",
            new("terminal", "terminal.footer.graphs"), "settings.footer.graphs"),
        new("Resource readings", "Terminal", "pane header cpu memory ram chart",
            new("terminal", "terminal.header.resources"), "settings.header.resources"),
        new("Flash the taskbar when an agent needs attention", "Terminal", "agent waiting done failed notification notify",
            new("terminal", "terminal.agentAttention"), "settings.agent-attention"),
        new("Copy text when you select it", "Terminal", "mouse clipboard selection copy on select",
            new("terminal", "terminal.copyOnSelect"), "settings.copy-on-select"),
        new("Paste with a right click", "Terminal", "mouse clipboard button menu",
            new("terminal", "terminal.rightClickPaste"), "settings.right-click-paste"),
        new("Cursor shape", "Terminal", "bar block underline caret",
            new("terminal", "terminal.cursorShape"), "settings.cursor-shape"),
        new("Blinking cursor", "Terminal", "caret blink animation",
            new("terminal", "terminal.cursorBlink"), "settings.cursor-blink"),
        new("When a program rings the bell", "Terminal", "beep sound notification mark tab",
            new("terminal", "terminal.bell"), "settings.bell"),
        new("Lines kept above the screen", "Terminal", "scrollback history buffer size",
            new("terminal", "terminal.scrollback"), "settings.scrollback"),
        new("When AL starts", "Sessions & startup", "startup start reopen resume last session home",
            new("sessions", "sessions.startup"), "settings.startup"),
        new("Default shell", "Sessions & startup", "terminal command powershell bash", new("sessions", "sessions.shell"), "settings.shell"),
        new("Load my shell startup files", "Sessions & startup", "profile rc script prompt powershell bash",
            new("sessions", "sessions.shellProfile"), "settings.shellProfile"),
        new("Custom shell", "Sessions & startup", "own executable program path arguments",
            new("sessions", "sessions.customShell"), "settings.customShell"),
        new("Limits for new shell terminals", "Sessions & startup",
            "cpu processor memory processes resources percent budget economical no limit",
            new("sessions", "sessions.limits"), "settings.limits"),
        new("Limit group for new terminals", "Sessions & startup", "admission domain standard small",
            new("sessions", "sessions.domain"), "settings.domain"),
        new("Group limits", "Sessions & startup", "admission domain limits", new("sessions", "sessions.groupLimits"),
            "settings.group-limits"),
        new("Keyboard shortcuts", "Keyboard", "key bindings commands palette", new("keyboard", "keyboard.shortcuts"), "settings.shortcuts"),
        new("Zoom terminal text with Ctrl+wheel", "Keyboard", "mouse scroll text size",
            new("keyboard", "keyboard.ctrlWheelZoom"), "settings.ctrl-wheel"),
        new("Agent accounts", "Agent accounts", "claude codex profile login sign in folder attach remove rename approve start default",
            new("agents", "agents.accounts"), "settings.agents"),
        .. FeatureOption.All.Select(option => option.SearchEntry),
        new("Reset this page", "Appearance", "defaults restore", new("appearance", "appearance.reset"), "settings.reset.appearance"),
        new("Reset this page", "Terminal", "defaults restore", new("terminal", "terminal.reset"), "settings.reset.terminal"),
        new("Reset this page", "Sessions & startup", "defaults restore", new("sessions", "sessions.reset"), "settings.reset.sessions"),
        new("Reset this page", "Keyboard", "defaults restore", new("keyboard", "keyboard.reset"), "settings.reset.keyboard"),
        new("Reset this page", "Features", "defaults restore", new("features", "features.reset"), "settings.reset.features")
    ]);
    internal static IReadOnlyList<Entry> PaletteCatalog { get; } = Array.AsReadOnly(Catalog.Where(entry =>
        entry.Target.FieldId is not ("appearance.theme" or "sessions.shell" or "sessions.customShell" or "sessions.domain" or "keyboard.shortcuts") &&
        // The palette opens the whole Features page. Its switches stay searchable even for hidden tools.
        entry.Target.PageId != "features" &&
        // A reset means little without its page in front of the person.
        !entry.Target.FieldId!.EndsWith(".reset", StringComparison.Ordinal)).ToArray());

    /// <param name="keys">Also finds the keyboard list by the names and keys of its actions.</param>
    internal static IReadOnlyList<Entry> Find(string query, ShortcutSelection? keys = null,
        DesktopFeatures features = default)
    {
        var terms = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (terms.Length == 0) return Array.Empty<Entry>();
        var matches = Catalog.Where(entry => terms.All(part => Matches(entry, part))).ToList();
        if (keys is not null && ShortcutCatalog.Actions.Any(action => action.IsAvailable(features) && keys.Found(action, terms)))
        {
            var list = Catalog.Single(entry => entry.Target.FieldId == "keyboard.shortcuts");
            matches.Remove(list);
            matches.Add(list with { Target = list.Target with { Filter = query.Trim() } });
        }
        return matches.DistinctBy(entry => entry.Target)
            .OrderByDescending(entry => Rank(entry, query))
            .ToArray();
    }

    private static int Rank(Entry entry, string query)
    {
        var normalized = query.Trim();
        if (string.Equals(entry.Label, normalized, StringComparison.OrdinalIgnoreCase)) return 4;
        if (entry.Label.StartsWith(normalized, StringComparison.OrdinalIgnoreCase)) return 3;
        if (entry.Label.Contains(normalized, StringComparison.OrdinalIgnoreCase)) return 2;
        return 1;
    }

    private static bool Matches(Entry entry, string term) =>
        entry.Label.Contains(term, StringComparison.OrdinalIgnoreCase) ||
        entry.Breadcrumb.Contains(term, StringComparison.OrdinalIgnoreCase) ||
        entry.Aliases.Contains(term, StringComparison.OrdinalIgnoreCase) ||
        entry.Target.FieldId?.Contains(term, StringComparison.OrdinalIgnoreCase) == true;
}
