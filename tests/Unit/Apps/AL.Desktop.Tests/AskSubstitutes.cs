using AL.Desktop;
using AL.Memory;

/// <summary>Projects, rows and local memory for the Ask AL checks. Nothing is read from this computer.</summary>
internal sealed class AskMemory : IAskSources, IActivityMemory, IVoiceSettings
{
    internal static readonly Guid Alpha = Guid.NewGuid();
    internal static readonly Guid Beta = Guid.NewGuid();
    /// <summary>A project that another window shows and Ask AL does not remember.</summary>
    internal static readonly Guid Elsewhere = Guid.NewGuid();
    internal static readonly AskProfile Profile = new(Guid.NewGuid(), "model");

    internal List<ActivityItem> Rows { get; } = [Row(Alpha, "one"), Row(Beta, "two")];
    internal List<ActivityItem> Failures { get; } = [];
    internal List<ActivityItem> Added { get; } = [];
    internal List<(Guid Project, long Through)> Read { get; } = [];
    internal List<ActivityQuery> Queries { get; } = [];
    internal HashSet<ActivityItem> Gone { get; } = [];
    internal bool Allowed { get; set; } = true;

    public AssistantOptions Options { get; set; } = Selected(Profile);
    public AssistantVoiceOptions Voice { get; set; } = new() { Sounds = false };
    public SharingConsent Consent { get; } = new();
    public int Revision { get; set; }
    public string Coverage { get; set; } = "";
    public DateTimeOffset? LastCompleteImport { get; set; }
    public ActivityItem[] Waiting { get; set; } = [];

    internal static AssistantOptions Selected(AskProfile? profile) =>
        new([new(Alpha, "Alpha", null, null), new(Beta, "Beta", null, null)], profile, 90, false);

    internal static ActivityItem Row(Guid project, string key, string kind = "agent", string state = "") =>
        new(key, project, DateTimeOffset.UtcNow.AddMinutes(-5), kind, "Title " + key, "Detail " + key, State: state);

    internal static ActivityItem Wait(Guid project, string key) => Row(project, key, "status", "waiting");

    public bool StillWaiting(ActivityItem item) => !Gone.Contains(item);

    public Task<ActivityPage> QueryAsync(ActivityQuery query, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Queries.Add(query);
        var rows = Rows.Where(row => query.Projects.Contains(row.ProjectId)).ToArray();
        return Task.FromResult(new ActivityPage(rows, null, 7)
        {
            Summary = [.. rows.GroupBy(row => row.ProjectId)
                .Select(group => new ActivitySummary(group.Key, group.Count(), group.First()))]
        });
    }

    public Task<IReadOnlyList<ActivityItem>> FailuresAsync(ActivityQuery query, CancellationToken token) =>
        Task.FromResult<IReadOnlyList<ActivityItem>>(Failures);

    public Task<ActivityItem?> FindAsync(Guid project, string key) =>
        Task.FromResult(Rows.FirstOrDefault(row => row.ProjectId == project && row.Key == key));

    public Task MarkReadAsync(Guid project, long through)
    {
        Read.Add((project, through));
        return Task.CompletedTask;
    }

    public Task AddDecisionAsync(ActivityItem item)
    {
        Added.Add(item);
        return Task.CompletedTask;
    }

    public Task<bool> StillAllowedAsync(int revision, CancellationToken token) =>
        Task.FromResult(Allowed && revision == Revision);
}
