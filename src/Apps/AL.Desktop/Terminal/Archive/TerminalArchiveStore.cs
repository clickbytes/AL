using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace AL.Desktop;

internal sealed record ArchivedTerminal(DateTimeOffset Created, string Text);

internal sealed class TerminalArchiveStore(string directory, TimeProvider? clock = null,
    int retentionDays = TerminalArchiveStore.DefaultDays, int capacity = TerminalArchiveStore.DefaultCapacity)
{
    internal const int DefaultDays = 1;
    internal const int DefaultCapacity = 32;
    internal const int MaximumBytes = 64 * 1024;
    private const int Header = 24;
    private const string Suffix = ".al-history";
    private readonly TimeProvider time = clock ?? TimeProvider.System;

    private string FileName(Guid id) => Path.Combine(directory, $"{id:N}{Suffix}");

    private FileStream Lock()
    {
        Directory.CreateDirectory(directory);
        return new FileStream(Path.Combine(directory, "archive.lock"), FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None);
    }

    internal void Save(Guid id, string text)
    {
        if (id == Guid.Empty) throw new ArgumentException("Missing session ID.");
        var length = Encoding.UTF8.GetByteCount(text);
        if (length is 0 or > MaximumBytes) throw new InvalidDataException("Archive exceeds 64 KiB or is empty.");
        using var guard = Lock();
        var data = new byte[Header + length];
        id.TryWriteBytes(data);
        BinaryPrimitives.WriteInt64LittleEndian(data.AsSpan(16), time.GetUtcNow().UtcTicks);
        Encoding.UTF8.GetBytes(text, data.AsSpan(Header));
        byte[] encrypted;
        try { encrypted = ArchiveProtection.Transform(data, true); }
        finally { CryptographicOperations.ZeroMemory(data); }
        var tmp = Path.Combine(directory, $"{Guid.NewGuid():N}.tmp");
        try
        {
            using (var file = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                file.Write(encrypted);
                file.Flush(true);
            }
            Prune(id);
            File.Move(tmp, FileName(id), true);
        }
        finally { File.Delete(tmp); }
    }

    internal ArchivedTerminal? Read(Guid id)
    {
        using var guard = Lock();
        return ReadLocked(id);
    }

    private ArchivedTerminal? ReadLocked(Guid id)
    {
        var path = FileName(id);
        if (!File.Exists(path)) return null;
        byte[] encrypted;
        using (var file = File.OpenRead(path))
        {
            if (file.Length is <= 0 or > MaximumBytes + 8192) throw new InvalidDataException("Invalid archive length.");
            encrypted = new byte[file.Length];
            file.ReadExactly(encrypted);
        }
        var plain = ArchiveProtection.Transform(encrypted, false);
        try
        {
            if (plain.Length is <= Header or > Header + MaximumBytes || new Guid(plain.AsSpan(0, 16)) != id)
                throw new InvalidDataException("Invalid archive identity.");
            var created = new DateTimeOffset(BinaryPrimitives.ReadInt64LittleEndian(plain.AsSpan(16)), TimeSpan.Zero);
            var age = time.GetUtcNow() - created;
            if (age < TimeSpan.Zero || age >= TimeSpan.FromDays(retentionDays))
            {
                File.Delete(path);
                return null;
            }
            return new(created, Encoding.UTF8.GetString(plain.AsSpan(Header)));
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }

    internal void Delete(Guid id)
    {
        using var guard = Lock();
        File.Delete(FileName(id));
    }

    internal void PurgeExpired()
    {
        if (!Directory.Exists(directory)) return;
        using var guard = Lock();
        Prune(null);
    }

    private void Prune(Guid? replacing)
    {
        var retained = new List<(Guid Id, DateTimeOffset Created)>();
        foreach (var file in Directory.EnumerateFiles(directory, "*" + Suffix))
        {
            if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(file), "N", out var id) || replacing == id) continue;
            try
            {
                if (ReadLocked(id) is { } stored) retained.Add((id, stored.Created));
            }
            catch (Exception e) when (e is CryptographicException or InvalidDataException or ArgumentOutOfRangeException)
            {
                retained.Add((id, DateTimeOffset.MinValue));
            }
        }
        foreach (var old in retained.OrderByDescending(row => row.Created).Skip(replacing is null ? capacity : capacity - 1))
            File.Delete(FileName(old.Id));
    }
}
