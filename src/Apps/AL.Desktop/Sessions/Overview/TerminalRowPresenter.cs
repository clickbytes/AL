using AL.Session.Contracts;

namespace AL.Desktop;

internal static class TerminalRowPresenter
{
    internal static TerminalRowModel Build(SessionInfo session, string? account, TerminalPlace? place, string? folder,
        bool readOnly, DateTimeOffset now) => new(
        place?.PaneName is { } name ? AgentPaneTitle.Named(name, account)
            : AgentPaneTitle.Compose(session.Shell, account),
        folder,
        place is null ? "In background" : $"{place.Session}, Screen {place.Screen}",
        RunningTime(session.StartedUtcTicks, now),
        session.Exited ? "Ended" : readOnly ? "Read-only" : null);

    private static string? RunningTime(long startedUtcTicks, DateTimeOffset now)
    {
        if (startedUtcTicks <= 0 || startedUtcTicks > now.UtcTicks) return null;
        var time = TimeSpan.FromTicks(now.UtcTicks - startedUtcTicks);
        if (time.TotalHours < 1) return $"{Math.Max(1, (int)time.TotalMinutes)} min";
        return time.TotalDays < 2 ? $"{(int)time.TotalHours} h" : $"{(int)time.TotalDays} days";
    }
}
