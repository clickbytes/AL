using System.Diagnostics;
using System.Text.Json;

namespace AL.Discovery;

public enum CliApprovalChange { New, Unchanged, Changed }

/// <summary>A damaged or unsupported file counts as nothing approved and is left as it is.</summary>
public enum CliApprovalStoreState { Ready, Damaged, Unsupported }

public sealed record CliApprovalComparison(CliApprovalChange Change, CliFileIdentity? Previous,
    CliApprovalStoreState Store);

/// <summary>
/// Remembers which file identities the user confirmed, keyed by full path. It informs a review and never
/// grants an approval.
/// </summary>
public sealed class CliApprovalStore(string path)
{
    private static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(2);

    public CliApprovalComparison Compare(CliApprovalSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var (state, document) = Read();
        var previous = document?.Approvals.FirstOrDefault(entry => entry.IsFor(snapshot.Candidate.FullPath))?.Identity;
        var change = previous is null ? CliApprovalChange.New
            : previous == snapshot.Identity ? CliApprovalChange.Unchanged : CliApprovalChange.Changed;
        return new CliApprovalComparison(change, previous, state);
    }

    /// <summary>
    /// The paths confirmed for one provider, the newest first. A damaged or unsupported file yields none. It says
    /// nothing about what is at these paths now.
    /// </summary>
    public IReadOnlyList<string> ApprovedPaths(string providerId)
    {
        ArgumentNullException.ThrowIfNull(providerId);
        // Saving appends, so the newest entry is the last one.
        return [.. (Read().Document?.Approvals ?? []).Where(entry => entry.ProviderId == providerId)
            .Select(entry => entry.FullPath).Reverse()];
    }

    /// <summary>Saves a confirmed identity. Nothing is written unless the result is <see cref="CliApprovalStoreState.Ready"/>.</summary>
    /// <param name="replacedPath">A path that the confirmed file takes the place of. Its entry is removed.</param>
    /// <exception cref="IOException">The file could not be written or another process holds it.</exception>
    /// <exception cref="UnauthorizedAccessException">The file is not writable.</exception>
    public CliApprovalStoreState Remember(CliApprovalSnapshot snapshot, string? replacedPath = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var (candidate, identity) = snapshot;
        var added = new CliApprovalEntry(candidate.ProviderId, candidate.FullPath, identity.Size, identity.LastWriteUtc,
            identity.Sha256);
        if (!added.IsValid()) throw new ArgumentException("The approval is invalid.", nameof(snapshot));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var writeLock = AcquireWriteLock();
        var (state, document) = Read();
        if (state != CliApprovalStoreState.Ready) return state;
        var entries = (document?.Approvals ?? []).Where(entry => !entry.IsFor(added.FullPath) &&
                (replacedPath is null || !entry.IsFor(replacedPath))).Append(added)
            .TakeLast(CliApprovalDocument.MaximumEntries).ToArray();
        Write(new CliApprovalDocument(CliApprovalDocument.CurrentVersion, entries));
        return CliApprovalStoreState.Ready;
    }

    private (CliApprovalStoreState State, CliApprovalDocument? Document) Read()
    {
        try
        {
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            return CliApprovalDocument.Parse(input);
        }
        catch (Exception failure) when (failure is FileNotFoundException or DirectoryNotFoundException)
        {
            return (CliApprovalStoreState.Ready, null);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return (CliApprovalStoreState.Damaged, null);
        }
    }

    private void Write(CliApprovalDocument document)
    {
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(output, document, CliApprovalJson.Default.CliApprovalDocument);
                if (output.Length > CliApprovalDocument.MaximumBytes) throw new IOException("The approval file is full.");
                output.Flush(flushToDisk: true);
            }
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }

    private FileStream AcquireWriteLock()
    {
        var elapsed = Stopwatch.StartNew();
        while (true)
        {
            try { return new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None); }
            catch (IOException failure) when ((failure.HResult & 0xffff) == 32 && elapsed.Elapsed < LockTimeout)
            { Thread.Sleep(20); }
        }
    }
}
