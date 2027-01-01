using AL.Agents;
using AL.Memory;
using AL.Session.Contracts;
using AL.Workspaces;

namespace AL.Desktop;

internal sealed record PaneObservation(Guid Workspace, Guid Screen, Guid Pane, Guid Generation,
    SessionInfo Session, Guid? Profile, AgentStatus? Agent);

internal sealed record ActivityBatch(ActivityItem[] Rows, string Coverage, ActivityItem[] Waiting, bool ScopeChanged = false);

/// <summary>Only project membership established by AL can associate a pane or run with a project.</summary>
internal static class ActivityCollector
{
    internal static async Task<ActivityBatch> CollectAsync(WorkspaceStores stores, AssistantOptions options,
        PaneObservation[] panes, bool import, CancellationToken token)
    {
        var catalog = stores.Projects().Load();
        var allowed = catalog.Projects.Select(p => p.Id).Intersect(options.Ids).ToHashSet();
        var since = DateTimeOffset.UtcNow.AddDays(-options.Days);
        var rows = new List<ActivityItem>();
        var missing = new HashSet<string>();
        var live = Live(panes, catalog, allowed).ToArray();
        rows.AddRange(live);
        if (allowed.Count != options.Projects.Length) return new([], "", [], ScopeChanged: true);
        if (import)
        {
            try
            {
                var links = stores.RunWorkspaces().LoadProjects();
                foreach (var run in AgentRunStore.OpenDefault().List())
                {
                    if (!links.TryGetValue(run.Id, out var project) || !allowed.Contains(project)) continue;
                    rows.AddRange(Run(project, run));
                }
            }
            catch (Exception e) when (AssistantOptions.Expected(e)) { missing.Add("agent history"); }

            foreach (var project in options.Projects.Where(p => allowed.Contains(p.Id)))
            {
                token.ThrowIfCancellationRequested();
                if (project.Repository is not null)
                {
                    try { rows.AddRange(await ProjectEvidence.CommitsAsync(project, since, token)); }
                    catch (Exception e) when (AssistantOptions.Expected(e)) { missing.Add("Git · " + project.Name); }
                }
                if (project.Reports is not null)
                {
                    try { rows.AddRange(ProjectEvidence.Reports(project, token)); }
                    catch (Exception e) when (AssistantOptions.Expected(e)) { missing.Add("CI · " + project.Name); }
                }
            }
        }
        var now = DateTimeOffset.UtcNow;
        return new(rows.Where(e => e.Occurred >= since && e.Occurred <= now).OrderBy(e => e.Occurred).ToArray(),
            missing.Count == 0 ? "" : "Unavailable: " + string.Join(", ", missing),
            live.Where(i => i.State == "waiting").ToArray());
    }

    private static IEnumerable<ActivityItem> Run(Guid project, AgentRun run)
    {
        var provider = AgentCatalog.BuiltIn.Find(run.AdapterId)?.DisplayName ?? "Agent";
        var operation = $"agent/{run.Id:N}";
        yield return new(operation + "/start", project, run.Started, "agent", provider + " started",
            Operation: operation, SessionId: run.Id, ProfileId: run.ProfileId, State: "started");
        if (run.Ended is not { } ended) yield break;
        var state = run.End == AgentRunEnd.Failed ? "failed" : "ended";
        yield return new(operation + "/end", project, ended, "agent", provider + " " + state,
            Operation: operation, State: state, SessionId: run.Id, ProfileId: run.ProfileId);
    }

    internal static IEnumerable<ActivityItem> Live(IEnumerable<PaneObservation> panes,
        WorkspaceProjectCatalog catalog, IReadOnlySet<Guid> allowed)
    {
        foreach (var group in panes.GroupBy(p => (p.Generation, p.Session.Id)))
        {
            // An observer from a different project cannot establish scope.
            var memberships = group.Select(p => catalog.Membership.GetValueOrDefault(p.Workspace)).Distinct().ToArray();
            if (memberships.Length != 1 || !allowed.Contains(memberships[0]) || group.Key.Generation == Guid.Empty) continue;
            var project = memberships[0];
            var source = group.OrderByDescending(p => p.Session.CanWrite).First();
            var session = source.Session;
            var operation = $"session/{source.Generation:N}/{session.Id:N}";
            var target = $"{source.Workspace:N}/{source.Screen:N}/{source.Pane:N}";
            if (session.StartedUtcTicks > 0 && session.StartedUtcTicks <= DateTime.MaxValue.Ticks && source.Profile is null)
                yield return new(operation + "/start", project, new(session.StartedUtcTicks, TimeSpan.Zero),
                    "terminal", "Terminal started", Operation: operation,
                    SessionId: session.Id, Generation: source.Generation, State: "started", Target: target);
            if (session.Exited || source.Agent is not { } status ||
                status.ChangedUtcTicks <= 0 || status.ChangedUtcTicks > DateTime.MaxValue.Ticks) continue;
            var state = status.State.ToString().ToLowerInvariant();
            yield return new($"{operation}/{state}/{status.ChangedUtcTicks}", project,
                new(status.ChangedUtcTicks, TimeSpan.Zero), "status", status.Text, Operation: operation,
                State: state, SessionId: session.Id, Generation: source.Generation, ProfileId: source.Profile, Target: target);
        }
    }
}
