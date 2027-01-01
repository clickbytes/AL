namespace AL.Desktop;

/// <summary>One set of developer tools per window. Closing the parent cancels just this set.</summary>
internal sealed class DevParts : IDisposable
{
    private readonly DevLifetime life;
    private readonly DevFaults faults;
    private readonly DevHud hud;

    internal DevParts(WindowContext window, DevMode mode, TerminalView empty, TabCpuSampler samples, DevActivity begin,
        DevHud hud, DevPaneActions panes, DevPreview preview, DevToolActions actions)
    {
        life = new(window.Life);
        Terminals = new(window.Panes, window.Host, empty, samples, life);
        Themes = new(Terminals, life, window.Theme, preview);
        var tools = new DevTools(Terminals, life, mode, Themes, window.Theme, window.Screens, actions);
        var bench = new DevBench(Terminals, life, window.Dialogs, begin);
        var stress = new DevStress(Terminals, life, window.Dialogs, begin);
        var flood = new DevFlood(Terminals, life, window.Dialogs, begin);
        var churn = new DevChurn(Terminals, life, window.Panes, window.Phases, window.Host, window.Defaults, panes);
        faults = new(Terminals, life, window.Dialogs);
        this.hud = hud;
        var chaos = new DevChaos(Terminals, life, window.Host, begin, churn, flood, faults, hud);
        Palette = new(mode, life, window.Notices, stress.Commands, bench.Commands, tools.Commands, chaos.Commands);
    }

    internal DevTerminals Terminals { get; }
    internal DevThemes Themes { get; }
    internal DevPalette Palette { get; }

    public void Dispose()
    {
        life.Dispose();
        faults.Dispose();
        hud.Dispose();
    }
}
