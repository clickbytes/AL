using Microsoft.Data.Sqlite;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AL.Memory;

/// <summary>Only project, timestamps, sequence, decision flag and an opaque deduplication token are indexed on disk.</summary>
internal sealed class ActivityPayload : IDisposable
{
    private const int KeySize = 32, NonceSize = 12, TagSize = 16;
    private readonly AesGcm cipher;
    private readonly byte[] indexKey;

    internal ActivityPayload(byte[] keys)
    {
        if (keys.Length != 2 * KeySize) throw new CryptographicException("Invalid AL Memory keys.");
        cipher = new AesGcm(keys.AsSpan(0, KeySize), TagSize);
        indexKey = keys[KeySize..];
    }

    internal static ActivityPayload Open(SqliteConnection db, SqliteTransaction tx)
    {
        using var select = db.CreateCommand();
        select.Transaction = tx;
        select.CommandText = "SELECT secret FROM configuration WHERE id = 1";
        var stored = select.ExecuteScalar() as byte[];
        var keys = stored is null ? RandomNumberGenerator.GetBytes(2 * KeySize) : WindowsKey.Unwrap(stored);
        try
        {
            if (stored is null)
            {
                using var create = db.CreateCommand();
                create.Transaction = tx;
                create.CommandText = "INSERT INTO configuration(id, secret, retention) VALUES (1, $key, 90)";
                create.Parameters.AddWithValue("$key", WindowsKey.Wrap(keys));
                create.ExecuteNonQuery();
            }
            return new ActivityPayload(keys);
        }
        finally { CryptographicOperations.ZeroMemory(keys); }
    }

    internal byte[] Run(Guid run) => Digest($"run/{run:N}");

    internal byte[] Identity(Guid project, string key)
    {
        return Digest($"id/{project:N}/{key}");
    }

    internal byte[] Thread(ActivityItem item)
    {
        var op = item.Operation.Length == 0 ? item.Key : item.Operation;
        return Digest($"op/{item.ProjectId:N}/{item.Kind}/{item.ProfileId:N}/{item.Worktree.Length}/{item.Worktree}/{op}");
    }

    internal byte[] Source(Guid project, string kind, string root) =>
        Digest($"source/{project:N}/{kind}/{root}");

    private byte[] Digest(string text)
    {
        var encoded = Encoding.UTF8.GetBytes(text);
        try { return HMACSHA256.HashData(indexKey, encoded); }
        finally { CryptographicOperations.ZeroMemory(encoded); }
    }

    internal byte[] Seal(ActivityItem item, byte[] identity)
    {
        var data = JsonSerializer.SerializeToUtf8Bytes(item, MemoryJson.Default.ActivityItem);
        try
        {
            var result = new byte[NonceSize + TagSize + data.Length];
            var nonce = result.AsSpan(0, NonceSize);
            RandomNumberGenerator.Fill(nonce);
            cipher.Encrypt(nonce, data, result.AsSpan(NonceSize + TagSize), result.AsSpan(NonceSize, TagSize), identity);
            return result;
        }
        finally { CryptographicOperations.ZeroMemory(data); }
    }

    internal ActivityItem Read(SqliteDataReader row)
    {
        var bytes = (byte[])row["payload"];
        if (bytes.Length < NonceSize + TagSize) throw new InvalidDataException("Invalid activity payload.");
        var plain = new byte[bytes.Length - NonceSize - TagSize];
        try
        {
            cipher.Decrypt(bytes.AsSpan(0, NonceSize), bytes.AsSpan(NonceSize + TagSize),
                bytes.AsSpan(NonceSize, TagSize), plain, (byte[])row["identity"]);
            var item = JsonSerializer.Deserialize(plain, MemoryJson.Default.ActivityItem);
            if (item is null || item.ProjectId != row.GetGuid(row.GetOrdinal("project")) ||
                item.Occurred.UtcTicks != (long)row["occurred"] || (item.Kind == "decision") != ((long)row["decision"] == 1))
                throw new InvalidDataException("Activity metadata does not match the stored record.");
            return item with { Sequence = (long)row["seq"] };
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }

    public void Dispose()
    {
        cipher.Dispose();
        CryptographicOperations.ZeroMemory(indexKey);
    }
}

[JsonSerializable(typeof(ActivityItem))]
internal partial class MemoryJson : JsonSerializerContext;
