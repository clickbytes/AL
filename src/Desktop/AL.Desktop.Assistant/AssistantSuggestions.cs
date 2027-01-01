using AL.Memory;

namespace AL.Desktop;

/// <summary>Passive hints in Ask only. Suppression lasts at most until all AL windows close.</summary>
internal sealed class AssistantSuggestions
{
    private readonly Dictionary<Guid, DateTimeOffset> suppressed = [];

    internal void Silence(Guid project, DateTimeOffset until) => suppressed[project] = until;
    internal void Clear() => suppressed.Clear();

    internal ActivityItem? Next(IEnumerable<ActivityItem> live, IReadOnlyList<Guid> scope, DateTimeOffset now)
    {
        if (now.Hour is < 8 or >= 22) return null;
        return live.Where(row => row.State == "waiting" && scope.Contains(row.ProjectId) &&
                suppressed.GetValueOrDefault(row.ProjectId) <= now && now - row.Occurred >= TimeSpan.FromSeconds(15))
            .MinBy(row => row.Occurred);
    }
}
