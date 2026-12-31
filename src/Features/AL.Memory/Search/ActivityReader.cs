using Microsoft.Data.Sqlite;

namespace AL.Memory;

/// <summary>Use short read snapshots. Continuations carry a logical high-water mark, never a pinned WAL reader.</summary>
internal sealed class ActivityReader(SqliteConnection db, ActivityPayload payload)
{
    private sealed record IndexScope(string Projects, bool Decisions, bool ExcludeDecisions, bool Unread, long DataVersion);
    private sealed record IndexRange(IndexScope Scope, DateTimeOffset From, DateTimeOffset To, long Through);
    private IndexRange? indexed;
    internal bool HasIndex => indexed is not null;

    internal void ClearIndex()
    {
        if (indexed is null) return;
        using var drop = db.CreateCommand();
        drop.CommandText = "DROP TABLE temp.words";
        drop.ExecuteNonQuery();
        indexed = null;
    }

    private long DataVersion()
    {
        using var command = db.CreateCommand();
        command.CommandText = "PRAGMA main.data_version";
        return (long)command.ExecuteScalar()!;
    }

    internal ActivityPage Read(ActivityQuery query, CancellationToken token)
    {
        var scope = ActivityDatabase.Scope(query.Projects.Order());
        var wanted = new IndexScope(scope, query.Decisions, query.ExcludeDecisions, query.Unread, DataVersion());
        if (indexed is not null && (indexed.Scope != wanted || string.IsNullOrWhiteSpace(query.Search) ||
            query.From < indexed.From || query.From >= indexed.To || query.To < indexed.To))
            ClearIndex();
        if (query.Projects.Count == 0) return new([], null, 0);
        using var tx = db.BeginTransaction(deferred: true);
        using var ceiling = db.CreateCommand();
        ceiling.Transaction = tx;
        ceiling.CommandText = "SELECT coalesce(max(seq),0) FROM activity";
        var through = (long)ceiling.ExecuteScalar()!;
        if (query.Cursor is { } cursor) through = Math.Min(through, cursor.Through);
        var where = """
            FROM activity a JOIN allowed p ON p.project=a.project
            WHERE a.project IN (SELECT value FROM json_each($scope))
              AND a.occurred >= $from AND a.occurred < $to AND a.seq <= $through
            """;
        if (query.Unread) where += " AND a.seq>p.seen";
        if (query.Decisions) where += " AND a.decision=1";
        if (query.ExcludeDecisions) where += " AND a.decision=0";

        string? match = null;
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var terms = ActivityTerms.Match(query.Search);
            if (terms.Length == 0) return new([], null, through);
            if (indexed is null || indexed.Through < through || indexed.To < query.To)
            {
                using var select = Create("SELECT a.*", indexed is null ? "" : " AND (a.seq>$last OR a.occurred>=$until)");
                if (indexed is not null)
                {
                    select.Parameters.AddWithValue("$last", indexed.Through);
                    select.Parameters.AddWithValue("$until", indexed.To.UtcTicks);
                }
                ActivityTerms.Index(db, tx, payload, select, indexed is null, token);
            }
            match = terms;
            where += " AND a.seq IN (SELECT rowid FROM temp.words WHERE words MATCH $match)";
        }

        // Count and fetch the newest evidence per project over the entire frozen result.
        using var count = Create("SELECT a.project,count(*)", " GROUP BY a.project");
        var groups = new Dictionary<Guid, long>();
        using (var rows = count.ExecuteReader())
        {
            while (rows.Read()) groups.Add(rows.GetGuid(0), rows.GetInt64(1));
        }

        const string order = " ORDER BY a.occurred DESC,a.seq DESC";
        var seek = query.Cursor is null ? "" : " AND (a.occurred,a.seq)<($at,$seq)";
        using var page = Create("SELECT a.*", seek + order + " LIMIT $limit");
        page.Parameters.AddWithValue("$limit", query.Limit + 1);
        if (query.Cursor is { } anchor)
        {
            page.Parameters.AddWithValue("$at", anchor.OccurredTicks);
            page.Parameters.AddWithValue("$seq", anchor.Sequence);
        }
        var items = new List<ActivityItem>();
        using (var rows = page.ExecuteReader())
        {
            while (rows.Read())
            {
                token.ThrowIfCancellationRequested();
                items.Add(payload.Read(rows));
            }
        }

        var heads = new List<ActivitySummary>();
        foreach (var (project, n) in groups)
        {
            token.ThrowIfCancellationRequested();
            var latest = query.Cursor is null ? items.FirstOrDefault(e => e.ProjectId == project) : null;
            if (latest is null)
            {
                using var head = Create("SELECT a.*", " AND a.project=$id" + order + " LIMIT 1");
                head.Parameters.AddWithValue("$id", project);
                using var row = head.ExecuteReader();
                if (!row.Read()) throw new InvalidDataException("Activity group is empty.");
                latest = payload.Read(row);
            }
            heads.Add(new(project, n, latest));
        }
        heads.Sort((a, b) => b.Latest.Occurred.CompareTo(a.Latest.Occurred));
        ActivityCursor? next = null;
        if (query.Balanced)
        {
            items = heads.Select(summary => summary.Latest).OrderByDescending(item => item.State == "waiting")
                .Concat(items).DistinctBy(item => item.Sequence).Take(query.Limit).OrderByDescending(item => item.Occurred)
                .ThenByDescending(item => item.Sequence).ToList();
        }
        else if (items.Count > query.Limit)
        {
            items.RemoveAt(query.Limit);
            next = new(through, items[^1].Occurred.UtcTicks, items[^1].Sequence);
        }
        token.ThrowIfCancellationRequested();
        tx.Commit();
        if (match is not null)
            indexed = new(wanted, query.From, query.To, Math.Max(through, indexed?.Through ?? 0));
        return new(items, next, through) { Summary = heads };

        SqliteCommand Create(string select, string tail = "")
        {
            var cmd = db.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = select + " " + where + tail;
            cmd.Parameters.AddWithValue("$scope", scope);
            cmd.Parameters.AddWithValue("$from", query.From.UtcTicks);
            cmd.Parameters.AddWithValue("$to", query.To.UtcTicks);
            cmd.Parameters.AddWithValue("$through", through);
            if (match is not null) cmd.Parameters.AddWithValue("$match", match);
            return cmd;
        }
    }
}
