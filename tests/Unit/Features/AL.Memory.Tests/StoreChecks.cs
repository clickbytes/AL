using System.Text;
using AL.Memory;

/// <summary>The store over one database: the second check reads what the first left, if it ran.</summary>
internal sealed class StoreChecks
{
    private const string Marker = "alcanaryfragment78123";
    private readonly CancellationToken ct = CancellationToken.None;
    private readonly TestClock clock = new(DateTimeOffset.Parse("2026-12-31T12:00:00+01:00"));
    private readonly bool memoryFirst;
    private readonly Guid[] projects = Enumerable.Range(0, 20).Select(_ => Guid.NewGuid()).ToArray();
    private readonly string path;

    internal StoreChecks(string folder, bool memoryFirst)
    {
        this.memoryFirst = memoryFirst;
        path = Path.Combine(folder, "memory.db");
    }

    internal Guid[] Projects => projects;

    internal async Task LifeOfTheStoreAsync()
    {
        var selected = projects[..2];
        var (a, b, blocked) = (projects[0], projects[1], projects[2]);
        var now = clock.GetUtcNow();
        var query = new ActivityQuery(projects, now.AddHours(-12), now);
        var tests = new[]
        {
            new ActivityItem("old", a, now.AddDays(-100), "commit", "expired"),
            new ActivityItem("head", a, now.AddHours(-12), "commit", "Błędy mikrofonu", Worktree:"feature"),
            new ActivityItem("excluded", blocked, now.AddMinutes(-2), "agent", "off limits"),
            new ActivityItem("error", a, now.AddMinutes(-5), "ci", "Failed build", State:"failed"),
            new ActivityItem("wait", b, now.AddMinutes(-7), "agent", "Agent waiting", State:"waiting"),
            new ActivityItem("retry", a, now.AddMinutes(-3), "ci", "Build succeeded", State:"passed"),
            new ActivityItem("decision-" + Marker, a, now.AddMinutes(-1), "decision", "Note",
                Detail:Marker, Worktree:Marker, Target:Marker, Operation:Marker),
            new ActivityItem("future", a, now, "commit", "after the cutoff"),
        };
        var all = query with { From = DateTimeOffset.MinValue, To = DateTimeOffset.MaxValue };
        await using (var db = new ActivityStore(path, clock))
        {
            await db.AppendAsync([tests[1]], ct);
            await db.SetScopeAsync(selected, 90, ct);
            if (memoryFirst)
                SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_e_sqlite3());
            Check((await db.QueryAsync(all, ct)).Items.Count == 0, "store starts closed");
            await db.AppendAsync([.. tests, .. tests], ct);
            var result = await db.QueryAsync(query, ct);
            Check(result.Items.Select(item => item.Key).SequenceEqual(["decision-" + Marker, "retry", "error", "wait", "head"]),
                "half-open UTC interval, duplicate rejection and project filtering");
            Check(result.Summary.Count == 2 && result.Summary.Sum(s => s.Count) == 5, "event counts and two project heads");
            Check((await db.QueryAsync(all, ct)).Items.Count == 6, "retention on import");
            var balanced = await db.QueryAsync(query with { Balanced = true, Limit = 2, ExcludeDecisions = true }, ct);
            Check(balanced.Items.Select(i => i.Key).SequenceEqual(["retry", "wait"]), "fair packet with private notes excluded");
            var decision = await db.QueryAsync(query with { Decisions = true, Search = Marker }, ct);
            Check(decision.Items.Single().Detail == Marker, "explicit decision search");
            Check((await db.QueryAsync(query with { Search = "blad mikrofon" }, ct)).Items.Single().Key == "head",
                "Polish folding and inflection");
            Check((await db.QueryAsync(query with { Search = "kompilacja sukces" }, ct)).Items.Single().Key == "retry",
                "Polish aliases");
            Check((await db.QueryAsync(query with { Search = "kompilacja sukces", ExcludeDecisions = true }, ct))
                .Items.Single().Key == "retry", "cache coverage ignores private notes");
            Check((await db.QueryAsync(query with { Search = "\" OR *" }, ct)).Items.Count == 0, "literal search");
            Check((await db.QueryAsync(query with { Search = "*(" }, ct)).Items.Count == 0, "empty tokens");
            Check((await db.QueryAsync(query with { Search = Marker }, ct)).Items.Count == 1, "private index available");
            CheckNoCanary();
            Check((await db.QueryAsync(query with { Search = Marker, ExcludeDecisions = true }, ct)).Items.Count == 0,
                "excluding notes drops their old search results");
            await db.ClearSearchAsync(ct);
            var first = await db.QueryAsync(query with { Limit = 2 }, ct);
            Check(first.Next is not null, "continuation");
            await db.AppendAsync([new("late", a, now.AddMinutes(-4), "ci", "delayed completion")], ct);
            var second = await db.QueryAsync(query with { Limit = 5, Cursor = first.Next }, ct);
            Check(second.Items.Select(i => i.Key).SequenceEqual(["error", "wait", "head"]), "late arrivals stay out of frozen pages");
            await db.MarkReadAsync(a, first.Through, ct);
            await db.MarkReadAsync(a, 0, ct);
            var fresh = await db.QueryAsync(query with { Unread = true }, ct);
            Check(fresh.Items.Select(i => i.Key).SequenceEqual(["late", "wait"]), "ack by ingestion sequence independently per project");
            Check((await db.QueryAsync(query with { Search = Marker }, ct)).Items.Count == 1, "cache before deletion");
            await db.DeleteAsync(b, "decision-" + Marker, ct);
            Check((await db.QueryAsync(query with { Decisions = true }, ct)).Items.Count == 1, "wrong project cannot delete");
            await db.DeleteAsync(a, "decision-" + Marker, ct);
            Check((await db.QueryAsync(query with { Search = Marker }, ct)).Items.Count == 0, "no residual search result");
            await SearchChecks.RunAsync(db, query, b, now);
            var before = (await db.QueryAsync(query, ct)).Items.Count(i => i.ProjectId == b);
            await db.SetScopeAsync([], 90, ct);
            await db.SetSourcesAsync([], ct);
            Check((await db.QueryAsync(query, ct)).Items.Count == 0, "a project outside the scope cannot be read");
            await db.SetScopeAsync(selected, 90, ct);
            Check(before > 0 && (await db.QueryAsync(query, ct)).Items.Count(i => i.ProjectId == b) == before,
                "leaving a project out of the scope keeps its memory");
            await db.ForgetAsync([b], ct);
            await db.SetScopeAsync(selected, 90, ct);
            Check((await db.QueryAsync(query, ct)).Items is { Count: > 0 } left && left.All(i => i.ProjectId == a),
                "forgetting a project deletes its events only");
            await FailureChecks.RunAsync(db, a, b, now);
            await SourceChecks.RunAsync(db, a, b, now, Marker);
            CheckNoCanary();
            await db.AppendAsync([new("remember", a, now.AddYears(-1), "decision", "Remember this")], ct);
            clock.Advance(TimeSpan.FromDays(91));
            Check((await db.QueryAsync(all, ct)).Items.Single().Key == "remember", "decisions do not expire");
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            try { await db.QueryAsync(all, cancellation.Token); throw new Exception("accepted pre-cancelled query"); }
            catch (OperationCanceledException) { }
        }
        CheckNoCanary();
        await using (var restarted = new ActivityStore(path, clock))
        {
            Check((await restarted.QueryAsync(all, ct)).Items.Count == 0, "a reopened store requires explicit scope");
            await restarted.SetScopeAsync([a], 90, ct);
            Check((await restarted.QueryAsync(all, ct)).Items.Single().Title == "Remember this", "protected storage round trip");
            var writes = Enumerable.Range(0, 512).Select(i => restarted.AppendAsync([new(
                i.ToString(),a,clock.GetUtcNow(),"session","Concurrent event")], ct)).ToArray();
            await Task.WhenAll(writes);
            var read = new List<string>();
            ActivityCursor? cursor = null;
            do
            {
                var page = await restarted.QueryAsync(all with { Cursor = cursor, Limit = 64 }, ct);
                cursor = page.Next;
                read.AddRange(page.Items.Select(i => i.Key));
            } while (cursor is not null);
            Check(read.Distinct().Count() == 513 && read.Count == 513, "no skips or repeats at tied timestamps and queue capacity");
        }
        Console.WriteLine("PASS AL.Memory scope, protection, retention, deduplication, cursor, catch-up, FTS and queue");
    }

    internal async Task StaleClientAsync()
    {
        var a = projects[0];
        var all = new ActivityQuery(projects, DateTimeOffset.MinValue, DateTimeOffset.MaxValue);
        await using (var observer = new ActivityStore(path, clock))
        await using (var owner = new ActivityStore(path, clock))
        {
            await observer.SetScopeAsync([a], 90, ct);
            await owner.ForgetAsync([a], ct);
            await observer.AppendAsync([new("wrong", a, clock.GetUtcNow(), "agent", "Ignored")], ct);
            Check((await observer.QueryAsync(all, ct)).Items.Count == 0, "stale client cannot see or recreate revoked data");
        }
    }

    private void CheckNoCanary()
    {
        foreach (var file in new[] { path, path + "-wal", path + "-journal" }.Where(File.Exists))
        {
            using var stream = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var buffer = new byte[stream.Length];
            stream.ReadExactly(buffer);
            Check(buffer.AsSpan().IndexOf(Encoding.UTF8.GetBytes(Marker)) < 0, "no plaintext in database or sidecars");
        }
    }

    private static void Check(bool success, string stage)
    {
        if (!success) throw new InvalidOperationException(stage);
    }
}

internal sealed class TestClock(DateTimeOffset now) : TimeProvider
{
    private DateTimeOffset value = now;
    public override DateTimeOffset GetUtcNow() => value;
    internal void Advance(TimeSpan span) => value += span;
}
