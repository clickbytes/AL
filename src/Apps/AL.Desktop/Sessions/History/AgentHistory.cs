using AL.Agents;
using AL.Workspaces;

namespace AL.Desktop;

/// <summary>What is known about the process of a run.</summary>
internal enum AgentRunPresence { Live, OtherHost, Unrecorded, Ended }

internal sealed record AgentHistoryConversation(string Id, string Name);

internal sealed record AgentHistoryProject(Guid Id, string Name, bool Suggested);

/// <param name="Mark">The state that has its own icon and colour. Null while the run is quiet or nothing is reported.</param>
/// <param name="Conversations">Those that this run offers to resume, the last used first.</param>
internal sealed record AgentHistoryRow(Guid Id, Guid ProfileId, string AdapterId, string Agent, string Account,
    string Folder, DateTimeOffset Started, DateTimeOffset LastActive, AgentRunPresence Presence, string State,
    AgentDisplayState? Mark,
    bool AccountKnown, bool FolderMissing, IReadOnlyList<AgentHistoryConversation> Conversations, string? Note,
    AgentHistoryProject? Project)
{
    internal string Title => $"{Agent} · {Account}";
    /// <summary>The title in the list. The account comes first, so that a cut takes the agent before the account.</summary>
    internal string ListTitle => $"{Account} · {Agent}";
    internal bool Waiting => Mark == AgentDisplayState.Waiting;
    internal bool Ended => Presence is AgentRunPresence.Ended or AgentRunPresence.Unrecorded;
    internal bool CanResume => Ended && AccountKnown && Conversations.Count > 0;
}

/// <summary>Everything the rows are built from, read before.</summary>
/// <param name="LiveSessions">The sessions of the connected host that have not exited.</param>
/// <param name="OtherHostRuns">Runs without an end whose process exists, though the connected host does not list them.</param>
internal sealed record AgentHistoryData(IReadOnlyList<AgentRun> Runs, IReadOnlyList<AgentProfile> Profiles,
    WorkspaceProjectCatalog Projects, IReadOnlyDictionary<Guid, Guid> RunWorkspaces,
    IReadOnlyDictionary<Guid, string> ProjectFolders, IReadOnlySet<Guid> LiveSessions, IReadOnlySet<Guid> OtherHostRuns,
    IReadOnlySet<string> MissingFolders, string Warning = "");

internal static class AgentHistory
{
    internal const string NoMessage = "No message was sent";
    internal const string OtherHost = "Running in another window's host";
    internal const string Unrecorded = "Ended without a record";
    internal const string Unconfirmed = "The CLI ended before it confirmed this conversation. If you cleared it first, this one is empty.";

    /// <summary>Live runs first, those that wait for the user before the others, then ended ones by last activity.</summary>
    /// <param name="states">Null while the states are unknown.</param>
    internal static IReadOnlyList<AgentHistoryRow> Rows(AgentHistoryData data,
        IReadOnlyDictionary<Guid, AgentStatus>? states)
    {
        // A conversation that several runs used belongs to the run that used it last.
        var owners = data.Runs.SelectMany(run => run.Conversations.Select(used => (Run: run, Used: used)))
            .GroupBy(item => item.Used.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.OrderByDescending(item => item.Used.LastUsed)
                .ThenByDescending(item => item.Run.Started).First().Run.Id, StringComparer.OrdinalIgnoreCase);
        return data.Runs.Select(run => Row(run, data, states, owners))
            .OrderBy(row => row.Presence switch { AgentRunPresence.Live => 0, AgentRunPresence.OtherHost => 1, _ => 2 })
            .ThenByDescending(row => row.Waiting)
            .ThenByDescending(row => row.LastActive).ThenBy(row => row.Id).ToArray();
    }

    /// <summary>True when both rows show and offer the same.</summary>
    internal static bool Same(AgentHistoryRow first, AgentHistoryRow second) =>
        first with { Conversations = second.Conversations } == second && first.Conversations.SequenceEqual(second.Conversations);

    /// <param name="project">Null for all runs, the empty ID for those without a project.</param>
    internal static IReadOnlyList<AgentHistoryRow> Filter(IReadOnlyList<AgentHistoryRow> rows, Guid? project) =>
        project is null ? rows : rows.Where(row => (row.Project?.Id ?? Guid.Empty) == project).ToArray();

    /// <summary>The rows whose account, agent, folder, project or state contains the text, whatever its case.</summary>
    internal static IReadOnlyList<AgentHistoryRow> Search(IReadOnlyList<AgentHistoryRow> rows, string? query)
    {
        var sought = query?.Trim();
        if (string.IsNullOrEmpty(sought)) return rows;
        bool Has(string value) => value.Contains(sought, StringComparison.OrdinalIgnoreCase);
        return rows.Where(row => Has(row.Title) || Has(row.ListTitle) || Has(row.Folder) || Has(row.State) ||
            row.Project is { } project && Has(project.Name)).ToArray();
    }

    /// <summary>True when the folder is the parent or lies below it, by whole path segments.</summary>
    internal static bool Contains(string parent, string folder)
    {
        var root = Normalize(parent);
        var path = Normalize(folder);
        return root.Length > 0 && (path.Equals(root, StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith(root + '\\', StringComparison.OrdinalIgnoreCase));
    }

    private static string Normalize(string folder) => folder.Replace('/', '\\').TrimEnd('\\');

    private static AgentHistoryRow Row(AgentRun run, AgentHistoryData data,
        IReadOnlyDictionary<Guid, AgentStatus>? states, Dictionary<string, Guid> owners)
    {
        var presence = run.Ended is not null ? AgentRunPresence.Ended
            : data.LiveSessions.Contains(run.Id) ? AgentRunPresence.Live
            : data.OtherHostRuns.Contains(run.Id) ? AgentRunPresence.OtherHost : AgentRunPresence.Unrecorded;
        var status = presence == AgentRunPresence.Live ? states?.GetValueOrDefault(run.Id) : null;
        var state = presence switch
        {
            // Without a report nothing says whether it is idle.
            AgentRunPresence.Live => status?.Text ?? "Running",
            AgentRunPresence.OtherHost => OtherHost,
            AgentRunPresence.Unrecorded => Unrecorded,
            _ => run.End switch
            {
                AgentRunEnd.Closed => "Closed",
                AgentRunEnd.HostStopped => "Host stopped",
                AgentRunEnd.Failed => "Failed",
                _ => "Ended"
            }
        };
        var account = data.Profiles.FirstOrDefault(profile => profile.Id == run.ProfileId && profile.AdapterId == run.AdapterId);
        var agent = AgentCatalog.BuiltIn.Find(run.AdapterId)?.DisplayName ?? run.AdapterId;
        var missing = data.MissingFolders.Contains(run.Folder);
        var ended = presence is AgentRunPresence.Ended or AgentRunPresence.Unrecorded;
        var offered = !ended ? [] : run.Conversations.Where(used => owners[used.Id] == run.Id)
            .OrderByDescending(used => used.LastUsed)
            .Select(used => new AgentHistoryConversation(used.Id, Name(used, run.Started))).ToArray();
        var note = presence == AgentRunPresence.OtherHost ? "Open it from a window of its host."
            : !ended ? null
            : run.Conversations.Count == 0 ? NoMessage
            : offered.Length == 0 ? "Its conversation is offered at a later run."
            : account is null ? "The account of this run was removed, so it cannot be resumed."
            : missing ? "The folder of this run is missing. Choose another folder to resume."
            : run.EndedUnconfirmed ? Unconfirmed : null;
        AgentDisplayState? mark = presence == AgentRunPresence.Live ? status?.State
            : run.End == AgentRunEnd.Failed ? AgentDisplayState.Failed : null;
        return new(run.Id, run.ProfileId, run.AdapterId, agent, account?.Name ?? AgentAccounts.UnknownAccount,
            run.Folder, run.Started, run.LastActive, presence, state, mark,
            account is not null, missing, offered, note, ProjectOf(run, data));
    }

    private static string Name(AgentRunConversation used, DateTimeOffset started)
    {
        var first = used.FirstUsed.ToLocalTime();
        var day = first.Date == started.ToLocalTime().Date ? "" : $"{first:d} ";
        return $"{day}{first:t} to {used.LastUsed.ToLocalTime():t} · {used.Id[..Math.Min(8, used.Id.Length)]}";
    }

    // The project of the AL session wins. A folder only suggests one and never changes membership.
    private static AgentHistoryProject? ProjectOf(AgentRun run, AgentHistoryData data)
    {
        var projects = data.Projects.Projects;
        if (data.RunWorkspaces.TryGetValue(run.Id, out var workspace) &&
            data.Projects.Membership.TryGetValue(workspace, out var member) &&
            projects.FirstOrDefault(project => project.Id == member) is { } explicitProject)
            return new(explicitProject.Id, explicitProject.Name, false);
        var suggested = projects
            .Where(project => data.ProjectFolders.TryGetValue(project.Id, out var folder) && Contains(folder, run.Folder))
            .OrderByDescending(project => Normalize(data.ProjectFolders[project.Id]).Length)
            .ThenBy(project => project.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
        return suggested is null ? null : new(suggested.Id, suggested.Name, true);
    }
}
