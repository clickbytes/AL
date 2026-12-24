namespace AL.Desktop;

internal static class SettingsFieldCatalog
{
    internal sealed record Entry(string Label, string Breadcrumb, string Aliases, SettingsTarget Target, string CommandId);

    internal static IReadOnlyList<Entry> Catalog { get; } = Array.AsReadOnly(new Entry[]
    {
        new("Theme", "Appearance · Themes", "color palette dark light", new("themes", "appearance.theme"), "settings.theme"),
        new("Default theme for new windows", "Appearance · Themes", "window default theme", new("themes", "appearance.defaultTheme"), "settings.default-theme"),
        new("Interface font", "Appearance · Typography", "ui family text font", new("typography", "appearance.uiFont"), "settings.ui-font"),
        new("Terminal font", "Appearance · Typography", "monospace family console font", new("typography", "appearance.terminalFont"), "settings.terminal-font"),
        new("Text size", "Appearance · Typography", "terminal font size", new("typography", "terminal.textSize"), "settings.text-size"),
        new("Effects", "Appearance · Effects", "motion transparency contrast", new("effects", "appearance.effects"), "settings.effects"),
        new("Footer folder", "Terminal", "path directory location", new("terminal", "terminal.footer.folder"), "settings.footer.folder"),
        new("Footer Git branch", "Terminal", "git branch version control", new("terminal", "terminal.footer.gitBranch"), "settings.footer.git-branch"),
        new("Footer CPU", "Terminal", "processor usage", new("terminal", "terminal.footer.cpu"), "settings.footer.cpu"),
        new("Footer memory", "Terminal", "ram usage", new("terminal", "terminal.footer.memory"), "settings.footer.memory"),
        new("Show footer resource graphs", "Terminal", "cpu memory sparkline history", new("terminal", "terminal.footer.graphs"), "settings.footer.graphs"),
        new("Resources in header", "Terminal", "cpu memory ram chart", new("terminal", "terminal.header.resources"), "settings.header.resources"),
        new("Flash the taskbar when an agent needs attention", "Terminal", "agent waiting done failed notification notify",
            new("terminal", "terminal.agentAttention"), "settings.agent-attention"),
        new("When AL starts", "Sessions & startup", "startup start reopen last session home",
            new("sessions", "sessions.startup"), "settings.startup"),
        new("Default shell", "Sessions & startup", "terminal command powershell bash", new("sessions", "sessions.shell"), "settings.shell"),
        new("Load my shell startup files", "Sessions & startup", "profile rc script prompt powershell bash",
            new("sessions", "sessions.shellProfile"), "settings.shellProfile"),
        new("Custom shell", "Sessions & startup", "own executable program path arguments",
            new("sessions", "sessions.customShell"), "settings.customShell"),
        new("Default terminal CPU limit", "Sessions & startup", "processor resources percent budget", new("sessions", "sessions.cpuLimit"), "settings.cpuLimit"),
        new("Admission domain", "Sessions & startup", "session access", new("sessions", "sessions.domain"), "settings.domain"),
        new("Edit shortcuts", "Keyboard", "key bindings commands palette", new("keyboard", "keyboard.shortcuts"), "settings.shortcuts"),
        new("Agent accounts", "Agent accounts", "claude codex profile login sign in folder attach remove rename approve start default",
            new("agents", "agents.accounts"), "settings.agents")
    });
    internal static IReadOnlyList<Entry> PaletteCatalog { get; } = Array.AsReadOnly(Catalog.Where(entry =>
        entry.Target.FieldId is not ("appearance.theme" or "sessions.shell" or "sessions.customShell" or "sessions.domain" or "keyboard.shortcuts")).ToArray());

    internal static IReadOnlyList<Entry> Find(string query, string keyboardIndex = "")
    {
        var terms = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (terms.Length == 0) return Array.Empty<Entry>();
        var matches = Catalog.Where(entry => terms.All(part => Matches(entry, part))).ToList();
        if (terms.All(part => keyboardIndex.Contains(part, StringComparison.OrdinalIgnoreCase)))
            matches.Add(Catalog.Single(entry => entry.Target.FieldId == "keyboard.shortcuts"));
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
