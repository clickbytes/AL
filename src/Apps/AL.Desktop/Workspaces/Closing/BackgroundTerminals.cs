using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>Terminals of the host that run without a pane in any open window.</summary>
internal static class BackgroundTerminals
{
    internal static int Count(IEnumerable<SessionInfo> sessions, IReadOnlyCollection<Func<Guid, bool>> windows) =>
        sessions.Count(session => !session.Exited && !windows.Any(shows => shows(session.Id)));
}
