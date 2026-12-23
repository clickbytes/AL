namespace AL.Desktop;

internal static class WaitingAgentCycle
{
    /// <summary>The waiting terminal after the current one, or the longest waiting one.</summary>
    internal static Guid? Next(IReadOnlyList<Guid> oldestFirst, Guid? current)
    {
        if (oldestFirst.Count == 0) return null;
        var index = -1;
        for (var candidate = 0; candidate < oldestFirst.Count; candidate++)
            if (oldestFirst[candidate] == current) index = candidate;
        return oldestFirst[(index + 1) % oldestFirst.Count];
    }
}
