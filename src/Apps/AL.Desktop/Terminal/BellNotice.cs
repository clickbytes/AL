using AL.Session.Contracts;

namespace AL.Desktop;

internal enum BellAction { MarkTheTab, MarkAndSound, Nothing }

/// <summary>Which terminals of one window rang since the last look, and which screen tabs carry a mark for it.</summary>
internal sealed class BellNotice
{
    private readonly Dictionary<Guid, long> counts = [];
    private readonly HashSet<Guid> marked = [];

    /// <summary>The first look at a terminal only notes its count, so that bells of the past mark nothing.</summary>
    internal IReadOnlySet<Guid> Rang(IReadOnlyList<SessionInfo> sessions)
    {
        var rang = new HashSet<Guid>();
        foreach (var session in sessions)
        {
            if (counts.TryGetValue(session.Id, out var before) && session.Bells > before) rang.Add(session.Id);
            counts[session.Id] = session.Bells;
        }
        return rang;
    }

    internal void Mark(Guid screen) => marked.Add(screen);
    internal void Open(Guid screen) => marked.Remove(screen);
    internal bool IsMarked(Guid screen) => marked.Contains(screen);
}
