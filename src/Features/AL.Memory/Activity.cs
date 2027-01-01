namespace AL.Memory;

/// <summary>An immutable source revision. A retry or a state change gets its own key.</summary>
public sealed record ActivityItem(string Key, Guid ProjectId, DateTimeOffset Occurred, string Kind, string Title,
    string Detail = "", string Worktree = "", string Operation = "", string State = "", Guid? SessionId = null,
    Guid? Generation = null, Guid? ProfileId = null, string Target = "", long Sequence = 0);

/// <summary>Half-open time window. Balanced selects one head per project before filling one packet by recency.</summary>
public sealed record ActivityQuery(IReadOnlyList<Guid> Projects, DateTimeOffset From, DateTimeOffset To,
    string Search = "", bool Unread = false, bool Decisions = false, int Limit = 100, ActivityCursor? Cursor = null,
    bool Balanced = false, bool ExcludeDecisions = false);

public sealed record ActivityCursor(long Through, long OccurredTicks, long Sequence);

public sealed record ActivitySummary(Guid ProjectId, long Count, ActivityItem Latest);

public sealed record ActivitySource(Guid ProjectId, string Kind, string Root);

/// <summary>Through is a snapshot ceiling. Only acknowledge it when all relevant rows have been reviewed.</summary>
public sealed record ActivityPage(IReadOnlyList<ActivityItem> Items, ActivityCursor? Next, long Through)
{
    public IReadOnlyList<ActivitySummary> Summary { get; init; } = [];
}

public interface IActivityQuery
{
    Task<ActivityPage> QueryAsync(ActivityQuery query, CancellationToken token);
}

public interface IActivityStore : IActivityQuery, IAsyncDisposable
{
    /// <summary>Select the projects that can be read and recorded. Projects left out stay stored but are unavailable.</summary>
    Task SetScopeAsync(IReadOnlyList<Guid> projects, int retentionDays, CancellationToken token);
    /// <summary>Delete all activity and decisions of these projects. Nothing else removes a project.</summary>
    Task ForgetAsync(IReadOnlyCollection<Guid> projects, CancellationToken token);
    /// <summary>In the selected projects, remove Git and CI data outside the currently trusted source roots.</summary>
    Task SetSourcesAsync(IReadOnlyList<ActivitySource> sources, CancellationToken token);
    Task AppendAsync(IReadOnlyList<ActivityItem> items, CancellationToken token);
    /// <summary>Latest 256 unresolved failures at the end of the given half-open interval.</summary>
    Task<IReadOnlyList<ActivityItem>> FailuresAsync(IReadOnlyList<Guid> projects, DateTimeOffset from,
        DateTimeOffset to, CancellationToken token, bool unread = false);
    Task ClearSearchAsync(CancellationToken token);
    Task MarkReadAsync(Guid projectId, long through, CancellationToken token);
    Task DeleteAsync(Guid projectId, string key, CancellationToken token);
}
