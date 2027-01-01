using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>All windows display CPU usage. Only the terminal's owner can report its resource limits.</summary>
internal sealed class TabMetering(TabCpuMonitor cpu, ResourceFocus focus, ReachedLimitNotices limits,
    Func<SessionInfo, string> accountTitle, Func<TabCpuState> state, Action refresh, IRedraw redraw)
{
    internal void Opened()
    {
        redraw.Sessions();
        cpu.Start(new(state, ObserveLimits, refresh));
    }

    internal void Closed()
    {
        cpu.Dispose();
        redraw.Sessions();
    }

    private void ObserveLimits(TabCpuTarget target, SessionInfo session, TerminalResourceSnapshot snapshot)
    {
        if (focus.Holder(target.Session) is not null)
            limits.Observe(target, $"{accountTitle(session)} · PID {session.ProcessId}", snapshot);
    }
}
