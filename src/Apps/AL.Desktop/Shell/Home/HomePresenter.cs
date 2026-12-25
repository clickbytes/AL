using System.Data.Common;

namespace AL.Desktop;

/// <summary>Decides what Home lists, from the saved sessions, the open windows and the host.</summary>
internal sealed class HomePresenter(
    SessionSummaryReader reader,
    Func<Task<LiveSessions>> readLive,
    Func<IReadOnlySet<Guid>> openSessions)
{
    internal const int RecentLimit = 5;
    private IReadOnlyList<SessionSummary>? sessions;
    private string? failure;
    private long revision;

    internal HomeModel Model(bool connected, int running) =>
        Build(sessions, openSessions(), connected, running) with { Failure = failure };

    /// <summary>Reads the saved sessions again. False when a newer read has started meanwhile.</summary>
    internal async Task<bool> ReadAsync()
    {
        var request = ++revision;
        try
        {
            // The same source as the Sessions page, so that both count the same terminals.
            var live = await readLive();
            var read = await Task.Run(() => reader.Read(live.Host, live.Open));
            if (request != revision) return false;
            (sessions, failure) = (read, null);
        }
        catch (Exception e) when (e is IOException or DbException or InvalidDataException or
            UnauthorizedAccessException or InvalidOperationException)
        {
            if (request != revision) return false;
            failure = $"Could not read saved sessions. {e.Message}";
        }
        return true;
    }

    /// <param name="sessions">The saved sessions, last used first. Null while they were not read.</param>
    /// <param name="open">Sessions that a window shows.</param>
    internal static HomeModel Build(IReadOnlyList<SessionSummary>? sessions, IReadOnlySet<Guid> open,
        bool connected, int running)
    {
        var host = connected ? $"Session host connected · {Count(running, "terminal")} running" : "Session host offline";
        if (sessions is null) return new([], [], false, host, null);
        if (sessions.Count == 0) return new([], [], true, null, null);
        var waiting = sessions.Where(session => session.Running > 0 && !open.Contains(session.Id))
            .Select(session => Row(session, $"{session.Running} running", null)).ToArray();
        var recent = sessions.Take(RecentLimit)
            .Select(session => Row(session, session.Running is not > 0
                    ? "not running" : $"{Count(session.Screens, "screen")} · {session.Running} running",
                session.LastUsed?.ToLocalTime().ToString("g"))).ToArray();
        return new(waiting, recent, false, host, null);
    }

    private static HomeRow Row(SessionSummary session, string detail, string? lastUsed) =>
        new(session.Id, session.Name, detail, lastUsed);

    private static string Count(int number, string noun) => $"{number} {noun}{(number == 1 ? "" : "s")}";
}
