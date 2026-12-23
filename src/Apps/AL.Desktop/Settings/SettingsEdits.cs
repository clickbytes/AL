namespace AL.Desktop;

// Each field contributes one change to the latest stored preferences, even when two windows edit concurrently.
internal sealed class SettingsEdits
{
    private readonly Dictionary<string, Func<DesktopPreferences, DesktopPreferences>> changes = [];

    internal bool Any => changes.Count != 0;
    internal void Clear() => changes.Clear();

    internal void Stage(string field, object? value, DesktopPreferences committed, string windowTheme)
    {
        Func<DesktopPreferences, DesktopPreferences> patch = field switch
        {
            "appearance.defaultTheme" when value is true => p => p with { Theme = windowTheme },
            "appearance.defaultTheme" when value is false => p => p,
            "appearance.uiFont" => p => p with { UiFamily = (string?)value },
            "appearance.terminalFont" => p => p with { TerminalFamily = (string?)value },
            "appearance.effects" => p => p with { ReducedEffects = (bool?)value },
            "terminal.textSize" => p => p with { TerminalFontSize = (int?)value },
            "sessions.cpuLimit" when value is int cpu => p => p with { DefaultTerminalCpuBasisPoints = cpu },
            "sessions.shellProfile" when value is bool load => p => p with { LoadShellProfile = load },
            "terminal.agentAttention" when value is bool flash => p => p with { FlashOnAgentAttention = flash ? null : false },
            "keyboard.ctrlWheelZoom" when value is bool enabled => p => p with { CtrlWheelZoom = enabled },
            "terminal.footer.folder" => Footer(FooterItems.Folder, value),
            "terminal.footer.gitBranch" => Footer(FooterItems.Git, value),
            "terminal.footer.cpu" => Footer(FooterItems.Cpu, value),
            "terminal.footer.memory" => Footer(FooterItems.Memory, value),
            "terminal.footer.graphs" when value is bool graphs => p => p with { ShowResourceGraphs = graphs },
            "terminal.header.resources" when value is ResourceHeaderMode mode => p => p with { ResourceHeader = mode },
            _ => throw new ArgumentOutOfRangeException(nameof(field), field, "Unknown settings edit.")
        };
        if (patch(committed) == committed) changes.Remove(field);
        else changes[field] = patch;
    }

    private static Func<DesktopPreferences, DesktopPreferences> Footer(FooterItems field, object? value)
    {
        if (value is not bool visible) throw new ArgumentException("Expected footer visibility.", nameof(value));
        return p => p.WithFooterVisibility(field, visible);
    }

    internal DesktopPreferences ApplyTo(DesktopPreferences preferences)
    {
        foreach (var patch in changes.Values) preferences = patch(preferences);
        return preferences;
    }
}
