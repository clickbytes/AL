using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace AL.Workspaces;

public sealed class WorkspaceSnapshotStore
{
    private const string Columns = "id,workspace_id,created_utc_ticks,name,kind,schema_version";
    private const string ReadColumns = Columns + ",CASE WHEN length(payload) <= $maximum THEN payload END";
    private const string NewestFirst = " ORDER BY created_utc_ticks DESC,id DESC";
    private readonly WorkspaceDatabase database;

    public WorkspaceSnapshotStore(string databasePath)
    {
        database = new WorkspaceDatabase(databasePath);
    }

    public void Save(WorkspaceSnapshot snapshot) => Save(snapshot, null);
    public void Save(WorkspaceSnapshot snapshot, string? initialName) => SaveCore(snapshot, null, initialName);

    public void SaveAutomatic(WorkspaceSnapshot snapshot, int keep) => SaveAutomatic(snapshot, keep, null);
    public void SaveAutomatic(WorkspaceSnapshot snapshot, int keep, string? initialName)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.Info.Kind != WorkspaceSnapshotKind.Automatic)
            throw new ArgumentException("Expected an automatic snapshot.", nameof(snapshot));
        if (keep is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(keep));
        SaveCore(snapshot, keep, initialName);
    }

    private void SaveCore(WorkspaceSnapshot snapshot, int? keep, string? initialName)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var payload = WorkspaceSnapshotCodec.Encode(snapshot);
        if (payload.Length > WorkspaceSnapshotValidation.MaximumPayloadBytes)
            throw new InvalidDataException("Workspace snapshot is too large.");

        using var db = database.Open(writable: true)!;
        using var transaction = db.BeginTransaction(deferred: false);
        WorkspaceDatabase.Migrate(db, transaction);
        using var insert = db.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = $"INSERT INTO workspace_snapshots ({Columns},payload) VALUES ($id,$workspace,$ticks,$name,$kind,$version,$payload)";
        var info = snapshot.Info;
        WorkspaceCatalogStore.EnsureEntry(db, transaction, info.WorkspaceId, initialName);
        insert.Parameters.AddWithValue("$id", Key(info.Id));
        insert.Parameters.AddWithValue("$workspace", Key(info.WorkspaceId));
        insert.Parameters.AddWithValue("$ticks", info.CreatedUtc.UtcTicks);
        insert.Parameters.AddWithValue("$name", (object?)info.Name ?? DBNull.Value);
        insert.Parameters.AddWithValue("$kind", (int)info.Kind);
        insert.Parameters.AddWithValue("$version", info.SchemaVersion);
        insert.Parameters.Add("$payload", SqliteType.Blob).Value = payload;
        insert.ExecuteNonQuery();
        if (keep is int count)
        {
            using var prune = db.CreateCommand();
            prune.Transaction = transaction;
            prune.CommandText = """
                DELETE FROM workspace_snapshots WHERE id IN (
                    SELECT id FROM workspace_snapshots WHERE workspace_id=$workspace AND kind=$kind
                    ORDER BY created_utc_ticks DESC,id DESC LIMIT -1 OFFSET $keep
                )
                """;
            prune.Parameters.AddWithValue("$workspace", Key(info.WorkspaceId));
            prune.Parameters.AddWithValue("$kind", (int)WorkspaceSnapshotKind.Automatic);
            prune.Parameters.AddWithValue("$keep", count);
            prune.ExecuteNonQuery();
        }
        transaction.Commit();
    }

    public IReadOnlyList<WorkspaceSnapshotInfo> List(Guid workspaceId, int limit = 100)
    {
        if (limit is < 1 or > 1000) throw new ArgumentOutOfRangeException(nameof(limit));
        using var db = database.Open(writable: false);
        if (db is null || WorkspaceDatabase.ReadVersion(db) == 0) return [];
        using var query = db.CreateCommand();
        query.CommandText = $"SELECT {Columns} FROM workspace_snapshots WHERE workspace_id=$workspace{NewestFirst} LIMIT $limit";
        query.Parameters.AddWithValue("$workspace", Key(workspaceId));
        query.Parameters.AddWithValue("$limit", limit);
        using var reader = query.ExecuteReader();
        var result = new List<WorkspaceSnapshotInfo>();
        while (reader.Read())
            if (ReadInfo(reader) is { } info) result.Add(info);
        return result.AsReadOnly();
    }

    public WorkspaceSnapshot? Load(Guid snapshotId) => ReadLatest(snapshotId, null);

    public WorkspaceSnapshot? Load(Guid workspaceId, Guid snapshotId) => ReadLatest(snapshotId, workspaceId);

    public WorkspaceSnapshot? LatestCompatible(Guid workspaceId) => ReadLatest(null, workspaceId);

    public Guid? LastSavedWorkspace()
    {
        using var db = database.Open(writable: false);
        if (db is null || WorkspaceDatabase.ReadVersion(db) == 0) return null;
        using var query = db.CreateCommand();
        query.CommandText = "SELECT workspace_id FROM workspace_snapshots" + NewestFirst + " LIMIT 1";
        return query.ExecuteScalar() is string key && Guid.TryParseExact(key, "D", out var id) && id != Guid.Empty ? id : null;
    }

    private WorkspaceSnapshot? ReadLatest(Guid? snapshotId, Guid? workspaceId)
    {
        using var db = database.Open(writable: false);
        if (db is null || WorkspaceDatabase.ReadVersion(db) == 0) return null;
        using var query = db.CreateCommand();
        query.CommandText = $"SELECT {ReadColumns} FROM workspace_snapshots WHERE "
            + (snapshotId.HasValue ? "id=$snapshot" : "workspace_id=$workspace")
            + (snapshotId.HasValue && workspaceId.HasValue ? " AND workspace_id=$workspace" : "")
            + NewestFirst;
        if (snapshotId is Guid snapshot) query.Parameters.AddWithValue("$snapshot", Key(snapshot));
        if (workspaceId is Guid workspace) query.Parameters.AddWithValue("$workspace", Key(workspace));
        query.Parameters.AddWithValue("$maximum", WorkspaceSnapshotValidation.MaximumPayloadBytes);
        using var reader = query.ExecuteReader();
        while (reader.Read())
        {
            if (ReadInfo(reader) is not { } info || !WorkspaceSnapshotCodec.IsSupported(info.SchemaVersion) || reader.IsDBNull(6))
                continue;
            try
            {
                return WorkspaceSnapshotCodec.Decode(info, reader.GetFieldValue<byte[]>(6));
            }
            catch (JsonException) { }
            catch (InvalidDataException) { }
        }
        return null;
    }

    public bool Delete(Guid snapshotId) => Delete(snapshotId, null);

    public bool Delete(Guid snapshotId, Guid? workspaceId)
    {
        if (!database.Exists) return false;
        using var db = database.Open(writable: true)!;
        using var transaction = db.BeginTransaction(deferred: false);
        WorkspaceDatabase.Migrate(db, transaction);
        using var command = db.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = workspaceId.HasValue
            ? "DELETE FROM workspace_snapshots WHERE id=$id AND workspace_id=$workspace"
            : "DELETE FROM workspace_snapshots WHERE id=$id";
        command.Parameters.AddWithValue("$id", Key(snapshotId));
        if (workspaceId is { } workspace) command.Parameters.AddWithValue("$workspace", Key(workspace));
        bool removed = command.ExecuteNonQuery() != 0;
        transaction.Commit();
        return removed;
    }

    private static string Key(Guid id) => id.ToString("D");

    private static WorkspaceSnapshotInfo? ReadInfo(SqliteDataReader reader)
    {
        if (!Guid.TryParse(reader.GetString(0), out var id) || !Guid.TryParse(reader.GetString(1), out var workspace)) return null;
        long ticks = reader.GetInt64(2);
        if (ticks <= 0 || ticks > DateTimeOffset.MaxValue.UtcTicks) return null;
        long kind = reader.GetInt64(4), version = reader.GetInt64(5);
        if (kind is < 0 or > int.MaxValue || version is < 1 or > int.MaxValue) return null;
        return new WorkspaceSnapshotInfo(id, workspace, new DateTimeOffset(ticks, TimeSpan.Zero),
            reader.IsDBNull(3) ? null : reader.GetString(3), (WorkspaceSnapshotKind)kind, (int)version);
    }
}
