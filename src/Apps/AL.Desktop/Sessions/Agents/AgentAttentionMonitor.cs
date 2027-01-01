using Avalonia.Controls;
using Avalonia.Threading;

namespace AL.Desktop;

/// <summary>Marks what the user looks at as seen and flashes the window of a terminal that needs them.</summary>
internal sealed class AgentAttentionMonitor(AgentStates states, AgentAttention rules,
    Func<IReadOnlyList<IAgentWindow>> windows, Action<IAgentWindow> flash)
{
    private DispatcherTimer? timer;
    private bool evaluating;

    internal static AgentAttentionMonitor Shared => AppServices.Current.Attention;

    internal static AgentAttentionMonitor ForOpenWindows(AgentStates states) =>
        new(states, new AgentAttention(TimeProvider.System), AgentWindows.Open, FlashShown);

    // A hidden session has no taskbar button. In the active window its tab already shows the agent.
    private static void FlashShown(IAgentWindow window)
    {
        var shown = window is TerminalWindow session ? session.ShownInFrame : (Window)window;
        if (ReferenceEquals(shown, window) || !shown.IsActive) TaskbarFlash.Flash(shown);
    }

    internal bool Running => timer is not null;

    internal void Start()
    {
        if (timer is not null) return;
        // The delays of the rules end without any new report, and panes change without one.
        timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        timer.Tick += (_, _) => Evaluate();
        states.Changed += Evaluate;
        Evaluate();
    }

    internal void Stop()
    {
        if (timer is null) return;
        timer.Stop();
        timer = null;
        states.Changed -= Evaluate;
    }

    internal void Evaluate()
    {
        // Marking a terminal as seen raises Changed again. The running pass already sees the result.
        if (evaluating) return;
        evaluating = true;
        try
        {
            var open = windows();
            var viewed = open.Select(window => window.ViewedSession).FirstOrDefault(session => session is not null);
            if (viewed is { } seen) states.MarkSeen(seen);
            if (open.Count > 0 && rules.Next(states.Reported, viewed, open[0].FlashesForAgents) is { } session)
                flash(open.FirstOrDefault(window => window.Shows(session)) ?? open[0]);
            if (timer is not null) timer.IsEnabled = states.Reported is { Count: > 0 };
        }
        finally { evaluating = false; }
    }
}
