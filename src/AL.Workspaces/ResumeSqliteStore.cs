using System.Security.Cryptography;
using System.Text;
using AL.Discovery;
using Microsoft.Data.Sqlite;

namespace AL.Workspaces;

internal static class WorkspaceSqliteProvider
{
    private static readonly Lazy<bool> Initialized = new(() =>
    {
        SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_e_sqlite3());
        return true;
    });

    internal static void EnsureInitialized() => _ = Initialized.Value;
}

public sealed class ResumeSqliteStore : IResumeAttemptStore
{
    private const string CreateSchema = """
        CREATE TABLE IF NOT EXISTS resume_attempts (
            session_id TEXT NOT NULL,
            source_generation TEXT NOT NULL,
            scope_digest BLOB NOT NULL CHECK(length(scope_digest)=32),
            reservation_id TEXT NOT NULL,
            state INTEGER NOT NULL CHECK(state BETWEEN 0 AND 3),
            result_generation TEXT,
            CHECK((state=1) = (result_generation IS NOT NULL)),
            PRIMARY KEY(session_id,source_generation)
        ) STRICT;
        """;
    private readonly string path;

    public ResumeSqliteStore(string databasePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);
        path = Path.GetFullPath(databasePath);
    }

    public ValueTask<ResumeReservation> ReserveAsync(ResumeAttemptKey key, ResumeAttemptScope scope,
        CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (key.SessionId == Guid.Empty || key.SourceGeneration == Guid.Empty)
            throw new ArgumentException("Expected a complete resume key.", nameof(key));
        cancellation.ThrowIfCancellationRequested();
        var digest = Digest(scope);
        using var db = Open();
        using var transaction = db.BeginTransaction(deferred: false);
        using (var schema = db.CreateCommand())
        {
            schema.Transaction = transaction;
            schema.CommandText = CreateSchema;
            schema.ExecuteNonQuery();
        }

        if (Find(db, key, scope, digest, transaction) is { } existing)
            return ValueTask.FromResult(existing);

        var attempt = new ResumeAttempt(Guid.NewGuid(), scope, ResumeAttemptState.Reserved);
        using var command = db.CreateCommand();
        command.Transaction = transaction;
        AddKey(command, key);
        command.CommandText = """
            INSERT INTO resume_attempts(session_id,source_generation,scope_digest,reservation_id,state)
            VALUES($session,$source,$scope,$reservation,$state)
            """;
        command.Parameters.Add("$scope", SqliteType.Blob).Value = digest;
        command.Parameters.AddWithValue("$reservation", Key(attempt.ReservationId));
        command.Parameters.AddWithValue("$state", (int)attempt.State);
        cancellation.ThrowIfCancellationRequested();
        command.ExecuteNonQuery();
        transaction.Commit();
        return ValueTask.FromResult(new ResumeReservation(true, attempt));
    }

    /// <summary>Reads an attempt for the exact caller scope without creating a reservation or database.</summary>
    public ValueTask<ResumeAttempt?> LookupAsync(ResumeAttemptKey key, ResumeAttemptScope scope,
        CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (key.SessionId == Guid.Empty || key.SourceGeneration == Guid.Empty)
            throw new ArgumentException("Expected a complete resume key.", nameof(key));
        cancellation.ThrowIfCancellationRequested();
        if (!File.Exists(path)) return ValueTask.FromResult<ResumeAttempt?>(null);
        using var db = Open(SqliteOpenMode.ReadOnly);
        if (!HasSchema(db)) return ValueTask.FromResult<ResumeAttempt?>(null);
        cancellation.ThrowIfCancellationRequested();
        var existing = Find(db, key, scope, Digest(scope));
        return ValueTask.FromResult<ResumeAttempt?>(existing is { ScopeMatches: true } match ? match.Attempt : null);
    }

    /// <summary>Persists a verified reconciliation only while the exact expected blocked row still exists.</summary>
    public ValueTask<bool> TryApplyReconciliationAsync(ResumeReconciliationTransition transition,
        CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(transition);
        cancellation.ThrowIfCancellationRequested();
        if (transition.Expected.State is not (ResumeAttemptState.Reserved or ResumeAttemptState.Unknown) ||
            transition.Completed.State is not (ResumeAttemptState.Started or ResumeAttemptState.NotStarted) ||
            transition.Expected.Scope != transition.Completed.Scope ||
            transition.Expected.ReservationId != transition.Completed.ReservationId || !File.Exists(path))
            return ValueTask.FromResult(false);
        using var db = Open(SqliteOpenMode.ReadWrite);
        if (!HasSchema(db)) return ValueTask.FromResult(false);
        return ValueTask.FromResult(Update(db, transition.Key, transition.Expected.State, transition.Completed, cancellation));
    }

    public ValueTask CompleteAsync(ResumeAttemptKey key, ResumeAttempt completed, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(completed);
        if (completed.State is ResumeAttemptState.Reserved || !Enum.IsDefined(completed.State) ||
            (completed.State == ResumeAttemptState.Started) != (completed.Generation is not null) ||
            completed.Generation == Guid.Empty || completed.Generation == key.SourceGeneration)
            throw new ArgumentException("Expected a valid final resume state.", nameof(completed));
        cancellation.ThrowIfCancellationRequested();
        using var db = Open();
        if (!Update(db, key, ResumeAttemptState.Reserved, completed, cancellation))
            throw new InvalidOperationException("The resume reservation is unavailable.");
        return ValueTask.CompletedTask;
    }

    private static bool Update(SqliteConnection db, ResumeAttemptKey key, ResumeAttemptState expected,
        ResumeAttempt completed, CancellationToken cancellation)
    {
        using var command = db.CreateCommand();
        AddKey(command, key);
        command.CommandText = """
            UPDATE resume_attempts SET state=$state,result_generation=$generation
            WHERE session_id=$session AND source_generation=$source AND scope_digest=$scope
            AND reservation_id=$reservation AND state=$expected AND result_generation IS NULL
            """;
        command.Parameters.Add("$scope", SqliteType.Blob).Value = Digest(completed.Scope);
        command.Parameters.AddWithValue("$reservation", Key(completed.ReservationId));
        command.Parameters.AddWithValue("$expected", (int)expected);
        command.Parameters.AddWithValue("$state", (int)completed.State);
        command.Parameters.AddWithValue("$generation", completed.Generation is { } generation ? Key(generation) : DBNull.Value);
        cancellation.ThrowIfCancellationRequested();
        return command.ExecuteNonQuery() == 1;
    }

    private static ResumeReservation? Find(SqliteConnection db, ResumeAttemptKey key, ResumeAttemptScope scope,
        byte[] digest, SqliteTransaction? transaction = null)
    {
        using var command = db.CreateCommand();
        command.Transaction = transaction;
        AddKey(command, key);
        command.CommandText = """
            SELECT scope_digest,reservation_id,state,result_generation FROM resume_attempts
            WHERE session_id=$session AND source_generation=$source
            """;
        using var row = command.ExecuteReader();
        if (!row.Read()) return null;
        if (!row.GetFieldValue<byte[]>(0).AsSpan().SequenceEqual(digest))
            return new ResumeReservation(false, new ResumeAttempt(Guid.Empty, scope, ResumeAttemptState.Reserved), ScopeMatches: false);
        return new ResumeReservation(false, new ResumeAttempt(Guid.ParseExact(row.GetString(1), "D"), scope,
            (ResumeAttemptState)row.GetInt32(2), row.IsDBNull(3) ? null : Guid.ParseExact(row.GetString(3), "D")));
    }

    private static bool HasSchema(SqliteConnection db)
    {
        using var command = db.CreateCommand();
        command.CommandText = "SELECT 1 FROM sqlite_schema WHERE type='table' AND name='resume_attempts'";
        return command.ExecuteScalar() is not null;
    }

    private SqliteConnection Open(SqliteOpenMode mode = SqliteOpenMode.ReadWriteCreate)
    {
        WorkspaceSqliteProvider.EnsureInitialized();
        var db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = mode,
            Pooling = false,
            DefaultTimeout = 5,
        }.ToString());
        try { db.Open(); return db; }
        catch { db.Dispose(); throw; }
    }

    private static void AddKey(SqliteCommand command, ResumeAttemptKey key)
    {
        command.Parameters.AddWithValue("$session", Key(key.SessionId));
        command.Parameters.AddWithValue("$source", Key(key.SourceGeneration));
    }

    private static string Key(Guid value) => value.ToString("D");

    private static byte[] Digest(ResumeAttemptScope scope)
    {
        var context = scope.Context;
        using var bytes = new MemoryStream();
        using (var writer = new BinaryWriter(bytes, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write("al-resume-scope-v1");
            writer.Write((int)scope.Kind);
            writer.Write(context.Adapter.Id);
            writer.Write(context.Adapter.IntegrationVersion);
            writer.Write(context.Adapter.InstallationId);
            writer.Write(context.ProfileId);
            writer.Write(context.ProjectId);
            writer.Write(context.AccountId);
            writer.Write(context.ResourceDomainId);
        }
        return SHA256.HashData(bytes.GetBuffer().AsSpan(0, checked((int)bytes.Length)));
    }
}
