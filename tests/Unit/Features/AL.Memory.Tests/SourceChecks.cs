using AL.Memory;

internal static class SourceChecks
{
    internal static async Task RunAsync(ActivityStore db, Guid a, Guid b, DateTimeOffset now, string marker)
    {
        var token = CancellationToken.None;
        var query = new ActivityQuery([a,b], now.AddMinutes(-1), now, Search: "evidencetest");
        var git = new ActivityItem("git", a, now.AddSeconds(-1), "git", "EvidenceTest", Worktree: marker);
        await db.AppendAsync([
            git, git with { ProjectId = b },
            git with { Key = "git-other", Worktree = "other" },
            git with { Key = "ci", Kind = "ci", State = "failed" },
            git with { Key = "runtime", Kind = "session" },
            git with { Key = "explicit", Kind = "decision" }
        ],token);
        var original = await db.QueryAsync(query,token);
        if (original.Items.Count != 6) throw new Exception("Missing original source");
        await db.MarkReadAsync(a, original.Through,token);
        if ((await db.FailuresAsync([a], query.From, now, token)).Count != 1 ||
            (await db.FailuresAsync([a], query.From, now, token, unread: true)).Count != 0)
            throw new Exception("Previously seen failures did not respect the attention filter.");
        await db.SetSourcesAsync([new(a, "git", marker), new(a, "ci", marker)],token);
        var kept = await db.QueryAsync(query,token);
        if (!kept.Items.Select(row => row.Key).ToHashSet().SetEquals(["git", "ci", "runtime", "explicit"]) ||
            kept.Items.Any(row => row.ProjectId == b))
            throw new Exception("A revoked project or repository retained search results.");
        await db.SetSourcesAsync([new(a, "git", marker)],token);
        if ((await db.QueryAsync(query,token)).Items.Count != 3 ||
            (await db.FailuresAsync([a], query.From, now, token)).Count != 0)
            throw new Exception("Git authority included CI results from the same directory.");
        await db.SetSourcesAsync([],token);
        var remaining = await db.QueryAsync(query,token);
        if (!remaining.Items.Select(row => row.Key).ToHashSet().SetEquals(["runtime","explicit"]))
            throw new Exception("Removing all repository sources touched unrelated activity.");
        var run = Guid.NewGuid();
        await db.AppendAsync([
            git with { Key = "ended", Kind = "agent", SessionId = run },
            git with { Key = "wait", Kind = "status", SessionId = run },
            git with { Key = "second", Kind = "agent", SessionId = Guid.NewGuid() }
        ], token);
        if ((await db.QueryAsync(query, token)).Items.Count != 5) throw new Exception("Missing run fixture");
        if ((await db.FindAsync(a, "ended", token))?.SessionId != run ||
            await db.FindAsync(b, "ended", token) is not null) throw new Exception("Source reference crossed a project.");
        await db.DeleteRunsAsync([run], token);
        if (await db.FindAsync(a, "ended", token) is not null) throw new Exception("Removed source still resolved.");
        if (!(await db.QueryAsync(query, token)).Items.Select(row => row.Key).ToHashSet()
            .SetEquals(["runtime", "explicit", "second"]))
            throw new Exception("Run deletion must revoke its projections and preserve unrelated activity.");
        await db.DeleteAsync(a,"explicit",token);
    }
}
