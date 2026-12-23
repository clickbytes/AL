using System.Security.Cryptography;

namespace AL.Agents;

/// <summary>
/// The history of agent runs, one encrypted file per run. The session host writes, because a run can end while no
/// window is open. Desktop reads and deletes. A file that cannot be read is skipped and ages out like the others.
/// </summary>
public sealed class AgentRunStore
{
    /// <summary>Runs without activity for longer than this are deleted.</summary>
    public static TimeSpan MaximumAge { get; } = TimeSpan.FromDays(90);
    public const int MaximumRuns = 500;

    private const int MaximumBytes = 256 * 1024;
    private const string Extension = ".run";
    private static readonly UserDataProtection Protection = new("AL agent run 1"u8.ToArray());
    private readonly string folder;

    public AgentRunStore(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        if (!Path.IsPathFullyQualified(folder)) throw new ArgumentException("The folder of the runs must be absolute.", nameof(folder));
        this.folder = folder;
    }

    /// <summary>Opens the runs next to the profiles of <see cref="AgentProfileLocation.Resolve"/>.</summary>
    public static AgentRunStore OpenDefault() => new(Path.Combine(Path.GetDirectoryName(AgentProfileLocation.Resolve())!, "runs"));

    /// <summary>All readable runs, the last active first.</summary>
    public IReadOnlyList<AgentRun> List() =>
        [.. Files().Select(file => Read(file.FullName)).OfType<AgentRun>().OrderByDescending(run => run.LastActive).ThenBy(run => run.Id)];

    public void Save(AgentRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        Directory.CreateDirectory(folder);
        var plain = AgentRunFormat.Write(run);
        byte[] data;
        try { data = Protection.Protect(plain); }
        finally { CryptographicOperations.ZeroMemory(plain); }
        var temporary = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.WriteAllBytes(temporary, data);
            Retry(() => File.Move(temporary, PathOf(run.Id), overwrite: true));
        }
        finally { File.Delete(temporary); }
    }

    public void Delete(IEnumerable<Guid> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);
        if (!Directory.Exists(folder)) return;
        foreach (var run in runs) Retry(() => File.Delete(PathOf(run)));
    }

    /// <summary>Deletes what is too old or too much, also files that cannot be read.</summary>
    /// <param name="keep">Runs of this host that still go on. Those of other hosts are found by their process.</param>
    public void Prune(DateTimeOffset now, IReadOnlySet<Guid> keep)
    {
        ArgumentNullException.ThrowIfNull(keep);
        if (!Directory.Exists(folder)) return;
        var kept = 0;
        foreach (var file in Files().OrderByDescending(file => file.LastWriteTimeUtc).ToArray())
        {
            if (keep.Contains(Id(file)!.Value) || now - file.LastWriteTimeUtc <= MaximumAge && ++kept <= MaximumRuns) continue;
            // Another host of this user can own it.
            if (Read(file.FullName) is { Ended: null } run && AgentRunProcess.IsRunning(run)) continue;
            DeleteQuietly(file);
        }
        // Left behind by a host that ended while it saved.
        foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*.tmp").ToArray())
            if (now - file.LastWriteTimeUtc > TimeSpan.FromDays(1)) DeleteQuietly(file);
    }

    private IEnumerable<FileInfo> Files() => Directory.Exists(folder)
        ? new DirectoryInfo(folder).EnumerateFiles("*" + Extension).Where(file => Id(file) is not null) : [];

    private static Guid? Id(FileInfo file) =>
        file.Extension == Extension && Guid.TryParseExact(Path.GetFileNameWithoutExtension(file.Name), "N", out var id) ? id : null;

    private string PathOf(Guid run) => Path.Combine(folder, run.ToString("N") + Extension);

    private static AgentRun? Read(string path)
    {
        byte[]? plain = null;
        try
        {
            byte[] data;
            // The host replaces the file at any moment.
            using (var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (input.Length is 0 or > MaximumBytes) return null;
                data = new byte[input.Length];
                input.ReadExactly(data);
            }
            plain = Protection.Unprotect(data);
            return AgentRunFormat.Read(plain) is { } run && path.EndsWith(run.Id.ToString("N") + Extension, StringComparison.OrdinalIgnoreCase)
                ? run : null;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or CryptographicException) { return null; }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }

    private static void DeleteQuietly(FileInfo file)
    {
        try { file.Delete(); }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) { }
    }

    // A reader can hold the file for a moment.
    private static void Retry(Action change)
    {
        for (var attempt = 0; ; attempt++)
        {
            try { change(); return; }
            catch (Exception failure) when (attempt < 10 && failure is IOException or UnauthorizedAccessException) { Thread.Sleep(20); }
        }
    }
}
