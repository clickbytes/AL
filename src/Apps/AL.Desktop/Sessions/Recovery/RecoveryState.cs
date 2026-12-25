namespace AL.Desktop;

/// <summary>How many terminals of a session run and how many have ended.</summary>
/// <param name="Unknown">The session host cannot say.</param>
internal readonly record struct RecoveryState(int Running, int Ended, bool Unknown)
{
    /// <summary>A terminal that several panes show counts once. An ended pane counts even when it kept no terminal.</summary>
    internal static RecoveryState Of(IEnumerable<SessionPane> panes)
    {
        var terminals = panes.Where(pane => pane.State != SessionPaneState.Empty)
            .GroupBy(pane => (object?)pane.Link ?? pane.Id)
            .Select(group => group.Select(pane => pane.State).ToArray())
            .ToArray();
        var running = terminals.Count(states =>
            states.Any(state => state is SessionPaneState.Running or SessionPaneState.InBackground));
        var unknown = terminals.Any(states => states.Contains(SessionPaneState.Unknown));
        return new(running, terminals.Length - running, unknown);
    }

    internal bool NeedsAttention => Unknown || Ended > 0;

    internal string Sentence
    {
        get
        {
            var total = Running + Ended;
            if (Unknown) return "The session host is offline, so the state is unknown.";
            // Panes without a terminal, or no panes: there is nothing to start again.
            if (total == 0) return "No terminal of this session has to be started again.";
            if (Ended == 0) return total == 1 ? "The terminal is running." : $"All {total} terminals are running.";
            if (Running == 0) return total == 1 ? "The terminal has ended." : $"All {total} terminals have ended.";
            return $"{Running} of {total} terminals {(Running == 1 ? "is" : "are")} still running. " +
                $"{Ended} {(Ended == 1 ? "has" : "have")} ended.";
        }
    }
}
