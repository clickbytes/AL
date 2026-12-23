using Avalonia.Media;

namespace AL.Desktop;

/// <summary>Theme colors of the agent states. The brushes are reused, so a theme change repaints the badges.</summary>
internal sealed class AgentStateBrushes
{
    private readonly SolidColorBrush working = new();
    private readonly SolidColorBrush waiting = new();
    private readonly SolidColorBrush done = new();
    private readonly SolidColorBrush failed = new();

    internal AgentStateBrushes() => Apply(new ThemeColors(TerminalTheme.Carbon));

    internal void Apply(ThemeColors colors)
    {
        working.Color = colors.Secondary;
        waiting.Color = colors.Warning;
        done.Color = colors.Success;
        failed.Color = colors.Danger;
    }

    internal IBrush For(AgentDisplayState state) => state switch
    {
        AgentDisplayState.Working => working,
        AgentDisplayState.Waiting => waiting,
        AgentDisplayState.Done => done,
        _ => failed
    };
}
