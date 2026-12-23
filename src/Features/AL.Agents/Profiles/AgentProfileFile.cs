using System.Diagnostics;

namespace AL.Agents;

/// <summary>
/// Locked reads and atomic replacement of the profile document. Readers take the lock too, so that Desktop and
/// SessionHost never read and replace the file at the same moment.
/// </summary>
internal sealed class AgentProfileFile
{
    private const int MaximumBytes = 1024 * 1024;
    private static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(2);
    private readonly string path;

    internal AgentProfileFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!Path.IsPathFullyQualified(path))
            throw new ArgumentException("The profile file path must be absolute.", nameof(path));
        this.path = path;
    }

    internal AgentProfile[] Read()
    {
        if (!File.Exists(path)) return [];
        using var held = Lock();
        return ReadUnlocked();
    }

    /// <summary>Saves the result of one change. Returning the same array saves nothing.</summary>
    internal void Update(Func<AgentProfile[], AgentProfile[]> change)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var held = Lock();
        var current = ReadUnlocked();
        var updated = change(current);
        if (!ReferenceEquals(current, updated)) Replace(updated);
    }

    private AgentProfile[] ReadUnlocked()
    {
        try
        {
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            return input.Length > MaximumBytes ? throw AgentProfileFormat.Damaged() : AgentProfileFormat.Read(input);
        }
        catch (FileNotFoundException) { return []; }
    }

    private void Replace(AgentProfile[] profiles)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                AgentProfileFormat.Write(output, profiles);
                if (output.Length > MaximumBytes) throw new InvalidOperationException("The agent profile list is full.");
                output.Flush(flushToDisk: true);
            }
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }

    private FileStream Lock()
    {
        var elapsed = Stopwatch.StartNew();
        while (true)
        {
            try { return new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None); }
            catch (IOException error) when ((error.HResult & 0xffff) == 32 && elapsed.Elapsed < LockTimeout)
            { Thread.Sleep(20); }
        }
    }
}
