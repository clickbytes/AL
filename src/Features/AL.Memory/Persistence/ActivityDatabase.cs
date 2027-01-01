using Microsoft.Data.Sqlite;

namespace AL.Memory;

/// <summary>One worker owns the connection, including temporary tables and transaction boundaries.</summary>
internal sealed class ActivityDatabase : IDisposable
{
    private static readonly Lazy<bool> Provider = new(() =>
    {
        SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_e_sqlite3());
        return true;
    });

    private readonly SqliteConnection connection;
    private readonly ActivityPayload payload;
    private readonly TimeProvider clock;
    private readonly ActivityReader reader;
    private DateTimeOffset nextPrune;
    private long lastSearch;
    private HashSet<Guid> approved = [];

    internal ActivityDatabase(string path, TimeProvider clock)
    {
        this.clock = clock;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        _ = Provider.Value;
        connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
            DefaultTimeout = 2,
            ForeignKeys = true
        }.ToString());
        try
        {
            connection.Open();
            using var configure = connection.CreateCommand();
            configure.CommandText = """
                PRAGMA temp_store=MEMORY;
                PRAGMA journal_mode=WAL;
                PRAGMA synchronous=FULL;
                PRAGMA secure_delete=ON;
                """;
            configure.ExecuteNonQuery();
            using var tx = connection.BeginTransaction();
            using var schema = Command(tx, """
                CREATE TABLE IF NOT EXISTS configuration(
                    id INTEGER PRIMARY KEY CHECK(id=1), secret BLOB NOT NULL, retention INTEGER NOT NULL);
                CREATE TABLE IF NOT EXISTS allowed(
                    project TEXT PRIMARY KEY, seen INTEGER NOT NULL DEFAULT 0);
                CREATE TABLE IF NOT EXISTS activity(
                    seq INTEGER PRIMARY KEY AUTOINCREMENT,
                    project TEXT NOT NULL REFERENCES allowed(project) ON DELETE CASCADE,
                    identity BLOB NOT NULL,
                    occurred INTEGER NOT NULL,
                    decision INTEGER NOT NULL,
                    failed INTEGER NOT NULL,
                    thread BLOB,
                    source BLOB,
                    run BLOB,
                    payload BLOB NOT NULL,
                    UNIQUE(project,identity));
                CREATE INDEX IF NOT EXISTS timeline ON activity(occurred,seq);
                CREATE INDEX IF NOT EXISTS runs ON activity(run) WHERE run IS NOT NULL;
                CREATE INDEX IF NOT EXISTS by_project ON activity(project,occurred,seq,decision);
                CREATE INDEX IF NOT EXISTS failures ON activity(project,occurred,seq) WHERE failed=1;
                CREATE INDEX IF NOT EXISTS retries ON activity(thread,occurred,seq) WHERE thread IS NOT NULL;
                """);
            schema.ExecuteNonQuery();
            payload = ActivityPayload.Open(connection, tx);
            tx.Commit();
            reader = new(connection, payload);
        }
        catch { connection.Dispose(); throw; }
    }

    internal void SetScope(HashSet<Guid> projects, int retentionDays, CancellationToken token)
    {
        // A failed permission change must not leave the previous scope active.
        approved.Clear();
        reader.ClearIndex();
        using var tx = connection.BeginTransaction();
        using var allow = Command(tx, """
            INSERT OR IGNORE INTO allowed(project) SELECT value FROM json_each($scope);
            UPDATE configuration SET retention=$days WHERE id=1;
            """);
        allow.Parameters.AddWithValue("$scope", Scope(projects));
        allow.Parameters.AddWithValue("$days", retentionDays);
        allow.ExecuteNonQuery();
        Prune(tx);
        token.ThrowIfCancellationRequested();
        tx.Commit();
        approved = projects;
    }

    internal void Forget(Guid[] projects, CancellationToken token)
    {
        approved.ExceptWith(projects);
        reader.ClearIndex();
        using var tx = connection.BeginTransaction();
        using var remove = Command(tx, "DELETE FROM allowed WHERE project IN (SELECT value FROM json_each($scope))");
        remove.Parameters.AddWithValue("$scope", Scope(projects));
        remove.ExecuteNonQuery();
        token.ThrowIfCancellationRequested();
        tx.Commit();
    }

    // Guid parameters are persisted in SQLite's uppercase format. The set contains only typed GUIDs.
    internal static string Scope(IEnumerable<Guid> projects) =>
        "[" + string.Join(',', projects.Select(id => $"\"{id:D}\"".ToUpperInvariant())) + "]";

    internal void SetSources(ActivitySource[] sources, CancellationToken token)
    {
        reader.ClearIndex();
        using var tx = connection.BeginTransaction();
        using var create = Command(tx, "CREATE TEMP TABLE roots(code BLOB PRIMARY KEY)");
        create.ExecuteNonQuery();
        using var insert = Command(tx, "INSERT OR IGNORE INTO temp.roots VALUES($code)");
        var code = insert.Parameters.Add("$code", SqliteType.Blob);
        foreach (var source in sources)
        {
            token.ThrowIfCancellationRequested();
            code.Value = payload.Source(source.ProjectId, source.Kind, source.Root);
            insert.ExecuteNonQuery();
        }
        using var purge = Command(tx, """
            DELETE FROM activity WHERE source IS NOT NULL AND source NOT IN (SELECT code FROM temp.roots)
                AND project IN (SELECT value FROM json_each($scope));
            DROP TABLE temp.roots;
            """);
        purge.Parameters.AddWithValue("$scope", Scope(approved));
        purge.ExecuteNonQuery();
        token.ThrowIfCancellationRequested();
        tx.Commit();
    }

    private long Cutoff(SqliteTransaction tx)
    {
        using var command = Command(tx, "SELECT retention FROM configuration WHERE id=1");
        return clock.GetUtcNow().AddDays(-(long)command.ExecuteScalar()!).UtcTicks;
    }

    private void Prune(SqliteTransaction tx)
    {
        using var command = Command(tx, "DELETE FROM activity WHERE decision=0 AND occurred<$cutoff");
        command.Parameters.AddWithValue("$cutoff", Cutoff(tx));
        command.ExecuteNonQuery();
    }

    private void Maintain()
    {
        if (clock.GetUtcNow() < nextPrune) return;
        reader.ClearIndex();
        using var tx = connection.BeginTransaction();
        Prune(tx);
        tx.Commit();
        nextPrune = clock.GetUtcNow().AddHours(1);
    }

    internal void Append(IEnumerable<ActivityItem> items)
    {
        Maintain();
        using var tx = connection.BeginTransaction();
        using var command = Command(tx, """
            INSERT INTO activity(project,identity,occurred,decision,failed,thread,source,run,payload)
            SELECT $project,$identity,$occurred,$decision,$failed,$thread,$source,$run,$payload
            WHERE EXISTS(SELECT 1 FROM allowed WHERE project=$project)
              AND NOT EXISTS(SELECT 1 FROM activity WHERE project=$project AND identity=$identity);
            """);
        var project = command.Parameters.Add("$project", SqliteType.Text);
        var identity = command.Parameters.Add("$identity", SqliteType.Blob);
        var occurred = command.Parameters.Add("$occurred", SqliteType.Integer);
        var decision = command.Parameters.Add("$decision", SqliteType.Integer);
        var thread = command.Parameters.Add("$thread", SqliteType.Blob);
        var failed = command.Parameters.Add("$failed", SqliteType.Integer);
        var source = command.Parameters.Add("$source", SqliteType.Blob);
        var run = command.Parameters.Add("$run", SqliteType.Blob);
        var body = command.Parameters.Add("$payload", SqliteType.Blob);
        var cutoff = Cutoff(tx);
        command.Prepare();
        foreach (var item in items)
        {
            bool keep = item.Kind == "decision";
            if (keep && !approved.Contains(item.ProjectId))
                throw new InvalidOperationException("The selected project is no longer available.");
            if (!approved.Contains(item.ProjectId) || !keep && item.Occurred.UtcTicks < cutoff) continue;
            var digest = payload.Identity(item.ProjectId, item.Key);
            project.Value = item.ProjectId;
            identity.Value = digest;
            occurred.Value = item.Occurred.UtcTicks;
            decision.Value = keep;
            var tracked = item.Kind is "ci" or "agent" or "status";
            thread.Value = tracked ? payload.Thread(item) : DBNull.Value;
            failed.Value = tracked && item.State == "failed";
            source.Value = item.Kind is "git" or "ci"
                ? payload.Source(item.ProjectId, item.Kind, item.Worktree) : DBNull.Value;
            run.Value = item.Kind is "agent" or "status" or "terminal" && item.SessionId is { } id
                ? payload.Run(id) : DBNull.Value;
            body.Value = payload.Seal(item, digest);
            if (command.ExecuteNonQuery() != 1 && keep && !Allowed(tx, item.ProjectId))
                throw new InvalidOperationException("The selected project is no longer available.");
        }
        tx.Commit();
    }

    private bool Allowed(SqliteTransaction tx, Guid project)
    {
        using var command = Command(tx, "SELECT 1 FROM allowed WHERE project=$project");
        command.Parameters.AddWithValue("$project", project);
        return command.ExecuteScalar() is not null;
    }

    internal ActivityPage Query(ActivityQuery query, CancellationToken token)
    {
        Maintain();
        var result = reader.Read(query with { Projects = query.Projects.Where(approved.Contains).ToArray() }, token);
        if (HasIndex) lastSearch = clock.GetTimestamp();
        return result;
    }

    internal bool HasIndex => reader.HasIndex;
    internal TimeSpan SearchAge => clock.GetElapsedTime(lastSearch);
    internal void ClearSearch() => reader.ClearIndex();

    internal ActivityPage Failures(Guid[] projects, DateTimeOffset from, DateTimeOffset to, bool unread, CancellationToken token)
    {
        Maintain();
        using var tx = connection.BeginTransaction(deferred: true);
        using var command = Command(tx, """
            SELECT a.* FROM activity a JOIN allowed p ON p.project=a.project
            WHERE a.failed=1 AND a.project IN (SELECT value FROM json_each($scope))
              AND a.occurred>=$from AND a.occurred<$to
              AND ($unread=0 OR a.seq>p.seen)
              AND NOT EXISTS (
                  SELECT 1 FROM activity n WHERE n.thread=a.thread AND n.occurred<$to
                      AND (n.occurred,n.seq)>(a.occurred,a.seq))
            ORDER BY a.occurred DESC, a.seq DESC LIMIT 256
            """);
        command.Parameters.AddWithValue("$scope", Scope(projects.Where(approved.Contains)));
        command.Parameters.AddWithValue("$unread", unread);
        command.Parameters.AddWithValue("$from", from.UtcTicks);
        command.Parameters.AddWithValue("$to", to.UtcTicks);
        var result = new List<ActivityItem>();
        using (var rows = command.ExecuteReader())
        {
            while (rows.Read())
            {
                token.ThrowIfCancellationRequested();
                result.Add(payload.Read(rows));
            }
        }
        tx.Commit();
        return new(result, null, 0);
    }

    internal ActivityPage? Find(Guid projectId, string key)
    {
        if (!approved.Contains(projectId)) return null;
        Maintain();
        using var tx = connection.BeginTransaction(deferred: true);
        using var command = Command(tx, """
            SELECT a.* FROM activity a JOIN allowed p ON p.project=a.project
            WHERE a.project=$project AND a.identity=$identity
            """);
        command.Parameters.AddWithValue("$project", projectId);
        command.Parameters.AddWithValue("$identity", payload.Identity(projectId, key));
        using var row = command.ExecuteReader();
        return row.Read() ? new([payload.Read(row)], null, 0) : null;
    }

    internal void DeleteRuns(Guid[] runs, CancellationToken token)
    {
        reader.ClearIndex();
        using var tx = connection.BeginTransaction();
        using var command = Command(tx, "DELETE FROM activity WHERE run=$run");
        var run = command.Parameters.Add("$run", SqliteType.Blob);
        foreach (var id in runs)
        {
            token.ThrowIfCancellationRequested();
            run.Value = payload.Run(id);
            command.ExecuteNonQuery();
        }
        tx.Commit();
    }

    internal void Delete(Guid projectId, string key)
    {
        if (!approved.Contains(projectId)) return;
        reader.ClearIndex();
        using var tx = connection.BeginTransaction();
        using var command = Command(tx, "DELETE FROM activity WHERE project=$id AND identity=$key");
        command.Parameters.AddWithValue("$id", projectId);
        command.Parameters.AddWithValue("$key", payload.Identity(projectId, key));
        command.ExecuteNonQuery();
        tx.Commit();
    }

    internal void MarkRead(Guid projectId, long through)
    {
        if (!approved.Contains(projectId)) return;
        reader.ClearIndex();
        using var tx = connection.BeginTransaction();
        using var command = Command(tx, """
            UPDATE allowed SET seen=max(seen,min($through,coalesce((SELECT max(seq) FROM activity),0)))
            WHERE project=$id
            """);
        command.Parameters.AddWithValue("$id", projectId);
        command.Parameters.AddWithValue("$through", through);
        command.ExecuteNonQuery();
        tx.Commit();
    }

    private SqliteCommand Command(SqliteTransaction tx, string text)
    {
        var command = connection.CreateCommand();
        command.Transaction = tx;
        command.CommandText = text;
        return command;
    }

    public void Dispose()
    {
        payload.Dispose();
        connection.Dispose();
    }
}
