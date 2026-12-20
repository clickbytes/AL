using System.Text.Json;

namespace AL.Desktop;

internal sealed class ConnectionProfileStore(string path)
{
    private const int MaximumDocumentBytes = 1024 * 1024;
    private static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(2);
    private enum DocumentState { Missing, Valid, Invalid, Unsupported }

    internal static ConnectionProfileStore Open()
    {
        var isolated = Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var instance)
            && instance != Guid.Empty;
        var folder = isolated
            ? Path.Combine(Path.GetTempPath(), "AL-connection-profile-tests", instance.ToString("N"))
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AL", "Connections");
        if (!Path.IsPathFullyQualified(folder))
            throw new InvalidOperationException("The connection profiles folder is unavailable.");
        return new ConnectionProfileStore(Path.Combine(folder, "profiles.json"));
    }

    internal static ConnectionProfileStore Open(string isolatedRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(isolatedRoot);
        if (!Path.IsPathFullyQualified(isolatedRoot))
            throw new ArgumentException("The connection profiles root must be an absolute path.", nameof(isolatedRoot));
        return new ConnectionProfileStore(Path.Combine(isolatedRoot, "profiles.json"));
    }

    internal IReadOnlyList<ConnectionProfile> List()
    {
        var (state, document) = ReadDocument();
        return state switch
        {
            DocumentState.Missing => Array.Empty<ConnectionProfile>(),
            DocumentState.Valid => document!.Profiles.ToArray(),
            DocumentState.Unsupported => throw Unsupported(),
            _ => throw Corrupt()
        };
    }

    internal ConnectionProfile Create(ConnectionProfile profile)
    {
        Validate(profile);
        UpdateDocument(profiles =>
        {
            if (profiles.Any(item => item.Id == profile.Id))
                throw new InvalidOperationException("A connection profile with this ID already exists.");
            return profiles.Append(profile).ToArray();
        });
        return profile;
    }

    internal ConnectionProfile Update(ConnectionProfile expected, ConnectionProfile replacement)
    {
        Validate(expected);
        Validate(replacement);
        if (expected.Id != replacement.Id)
            throw new ArgumentException("An edited connection profile must keep its ID.", nameof(replacement));
        UpdateDocument(profiles =>
        {
            int index = Array.FindIndex(profiles, item => item.Id == expected.Id);
            if (index < 0 || profiles[index] != expected)
                throw new InvalidOperationException("This connection profile changed in another window. Reload it before saving.");
            var updated = profiles.ToArray();
            updated[index] = replacement;
            return updated;
        });
        return replacement;
    }

    internal bool Delete(Guid id, ConnectionProfile expected)
    {
        if (id == Guid.Empty || expected.Id != id)
            throw new ArgumentException("The expected profile must match the requested ID.", nameof(expected));
        Validate(expected);
        bool removed = false;
        UpdateDocument(profiles =>
        {
            int index = Array.FindIndex(profiles, item => item.Id == id);
            if (index < 0) return profiles;
            if (profiles[index] != expected)
                throw new InvalidOperationException("This connection profile changed in another window. Reload it before deleting.");
            removed = true;
            return profiles.Where(item => item.Id != id).ToArray();
        });
        return removed;
    }

    private void UpdateDocument(Func<ConnectionProfile[], ConnectionProfile[]> update)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var saveLock = AcquireWriteLock();
        var (state, current) = ReadDocument();
        if (state == DocumentState.Unsupported) throw Unsupported();
        if (state == DocumentState.Invalid) throw Corrupt();
        var profiles = update(current?.Profiles.ToArray() ?? []);
        var document = new ConnectionProfileDocument(ConnectionProfileDocument.CurrentVersion, profiles);
        if (!document.IsValid()) throw new InvalidOperationException("The selected connection profile is invalid.");

        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(output, document, ConnectionProfileJson.Default.ConnectionProfileDocument);
                if (output.Length > MaximumDocumentBytes)
                    throw new InvalidOperationException("The connection catalog is full.");
                output.Flush(flushToDisk: true);
            }
            File.Move(temporary, path, overwrite: true);
            return;
        }
        finally { File.Delete(temporary); }
    }

    private FileStream AcquireWriteLock()
    {
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            try { return new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None); }
            catch (IOException error) when ((error.HResult & 0xffff) == 32 && elapsed.Elapsed < LockTimeout)
            { Thread.Sleep(20); }
        }
    }

    private (DocumentState State, ConnectionProfileDocument? Document) ReadDocument()
    {
        try
        {
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (input.Length > MaximumDocumentBytes) return (DocumentState.Invalid, null);
            using var parsed = JsonDocument.Parse(input, new JsonDocumentOptions { AllowDuplicateProperties = false });
            var root = parsed.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(nameof(ConnectionProfileDocument.Version), out var version) ||
                version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out int number))
                return (DocumentState.Invalid, null);
            if (number != ConnectionProfileDocument.CurrentVersion) return (DocumentState.Unsupported, null);
            var document = root.Deserialize(ConnectionProfileJson.Default.ConnectionProfileDocument);
            return document is not null && document.IsValid()
                ? (DocumentState.Valid, document)
                : (DocumentState.Invalid, null);
        }
        catch (Exception failure) when (failure is FileNotFoundException or DirectoryNotFoundException)
        { return (DocumentState.Missing, null); }
        catch (JsonException) { return (DocumentState.Invalid, null); }
    }

    private static void Validate(ConnectionProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (!profile.IsValid()) throw new ArgumentException("The connection profile is invalid.", nameof(profile));
    }

    private static InvalidOperationException Unsupported() =>
        new("Connection profiles use an unsupported version. Open them with a compatible version of AL.");

    private static InvalidOperationException Corrupt() =>
        new("Connection profiles could not be saved or read. Back up and repair profiles.json before retrying.");
}
