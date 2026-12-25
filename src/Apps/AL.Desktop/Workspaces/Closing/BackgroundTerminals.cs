using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>Terminals of the host that run without a pane in any open window or saved session.</summary>
internal static class BackgroundTerminals
{
    /// <param name="saved">The terminals that the layout of a session without an open window holds.</param>
    internal static SessionInfo[] Find(IEnumerable<SessionInfo> sessions, IReadOnlyCollection<Func<Guid, bool>> windows,
        IReadOnlySet<Guid>? saved = null) =>
        sessions.Where(session => !session.Exited && saved?.Contains(session.Id) != true &&
            !windows.Any(shows => shows(session.Id))).ToArray();

    internal static int Count(IEnumerable<SessionInfo> sessions, IReadOnlyCollection<Func<Guid, bool>> windows,
        IReadOnlySet<Guid>? saved = null) => Find(sessions, windows, saved).Length;
}
