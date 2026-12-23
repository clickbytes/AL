using System.Buffers.Binary;
using System.Security.Cryptography;

namespace AL.Discovery;

public enum CliSource { Path, Manual }
public enum CliFileKind { NativeExecutable, Wrapper, ReparseAlias }

public sealed record CliCandidate(string ProviderId, string DisplayName, string FullPath, CliSource Source,
    int? PathIndex, int? ExtensionIndex, CliFileKind FileKind)
{
    public string HostEnvironment => "windows-local";
    public bool CanRequestApproval => FileKind == CliFileKind.NativeExecutable;
}

public sealed record CliFileIdentity(long Size, DateTime LastWriteUtc, string Sha256);
public sealed record CliApprovalSnapshot(CliCandidate Candidate, CliFileIdentity Identity);
public sealed record CliApproval(CliCandidate Candidate, CliFileIdentity Identity);

/// <summary>Finds known CLI files using bounded input and filesystem metadata, without invoking them.</summary>
public static class CliDiscovery
{
    public const int MaximumPathEntries = 128;
    public const int MaximumPathExtensions = 16;
    private const int MaximumPathLength = 4096;
    private const long MaximumIdentityBytes = 1024L * 1024 * 1024;
    private static readonly string[] Extensions = [".exe", ".com", ".cmd", ".bat", ".ps1"];

    private sealed record Spec(string Id, string Name, string ExecutableName);

    private static readonly Spec[] Known =
    [
        new("codex", "Codex", "codex"),
        new("claude", "Claude Code", "claude"),
        new("gemini", "Gemini CLI", "gemini"),
        new("qwen", "Qwen Code", "qwen"),
        new("copilot", "GitHub Copilot CLI", "copilot"),
        new("opencode", "OpenCode", "opencode"),
        new("aider", "Aider", "aider"),
        new("git", "Git", "git"),
        new("python", "Python", "python")
    ];
    /// <summary>The executable that the user chose as a shell. It equals the host's <c>KnownShells.Custom</c>.</summary>
    public const string CustomProviderId = "custom";

    private static readonly Spec Generic = new("generic", "Generic CLI", "");
    private static readonly Spec Custom = new(CustomProviderId, "Custom executable", "");

    public static IReadOnlyList<CliCandidate> Scan(IEnumerable<string> pathEntries, IEnumerable<string> pathExtensions)
    {
        ArgumentNullException.ThrowIfNull(pathEntries);
        ArgumentNullException.ThrowIfNull(pathExtensions);
        var extensions = pathExtensions.Take(MaximumPathExtensions)
            .Select((value, index) => (Value: KnownExtension(value), Index: index))
            .Where(item => item.Value is not null).ToArray();
        var candidates = new List<CliCandidate>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (value, pathIndex) in pathEntries.Take(MaximumPathEntries).Select((value, index) => (value, index)))
        {
            var directory = LocalPath(value, quoted: true);
            if (directory is null || !Directory.Exists(directory)) continue;
            foreach (var spec in Known)
            foreach (var (extension, extensionIndex) in extensions)
            {
                var path = Path.Combine(directory, spec.ExecutableName + extension);
                if (!seen.Add(path)) continue;
                if (Inspect(path) is { } fileKind)
                    candidates.Add(new CliCandidate(spec.Id, spec.Name, path, CliSource.Path, pathIndex, extensionIndex, fileKind));
            }
        }
        return candidates.AsReadOnly();
    }

    public static CliCandidate? ManualCandidate(string providerId, string absolutePath)
    {
        // Chosen by hand only: Scan looks for the known names.
        var spec = providerId == Generic.Id ? Generic : providerId == Custom.Id ? Custom
            : Known.FirstOrDefault(item => item.Id == providerId);
        var path = LocalPath(absolutePath, quoted: false);
        if (spec is null || path is null || KnownExtension(Path.GetExtension(path)) is null || Inspect(path) is not { } kind)
            return null;
        return new CliCandidate(spec.Id, spec.Name, path, CliSource.Manual, null, null, kind);
    }

    /// <summary>Captures the identity that the caller will present for approval.</summary>
    public static CliApprovalSnapshot? PrepareApproval(CliCandidate candidate, IEnumerable<string> pathEntries,
        IEnumerable<string> pathExtensions)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        return IsCurrent(candidate, pathEntries, pathExtensions) && Fingerprint(candidate.FullPath) is { } identity
            ? new CliApprovalSnapshot(candidate, identity) : null;
    }

    /// <summary>Approves only the previously presented file and provenance after explicit user consent.</summary>
    public static CliApproval? Approve(CliApprovalSnapshot snapshot, IEnumerable<string> pathEntries,
        IEnumerable<string> pathExtensions)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var approval = new CliApproval(snapshot.Candidate, snapshot.Identity);
        return IsApproved(approval, pathEntries, pathExtensions) ? approval : null;
    }

    /// <summary>Revalidates the approved file and provenance. Call immediately before any separately authorized launch.</summary>
    public static bool IsApproved(CliApproval approval, IEnumerable<string> pathEntries, IEnumerable<string> pathExtensions)
    {
        ArgumentNullException.ThrowIfNull(approval);
        return IsCurrent(approval.Candidate, pathEntries, pathExtensions) &&
            Fingerprint(approval.Candidate.FullPath) is { } identity && approval.Identity == identity;
    }

    private static bool IsCurrent(CliCandidate candidate, IEnumerable<string> pathEntries, IEnumerable<string> pathExtensions)
    {
        if (!candidate.CanRequestApproval) return false;
        return candidate.Source switch
        {
            CliSource.Manual => ManualCandidate(candidate.ProviderId, candidate.FullPath) == candidate,
            CliSource.Path => Scan(pathEntries, pathExtensions).Contains(candidate),
            _ => false
        };
    }

    private static string? KnownExtension(string? value)
    {
        if (value is not { Length: 4 }) return null;
        return Extensions.FirstOrDefault(extension => string.Equals(extension, value, StringComparison.OrdinalIgnoreCase));
    }

    private static string? LocalPath(string? value, bool quoted)
    {
        if (value is not { Length: > 0 and <= MaximumPathLength }) return null;
        var path = quoted && value.Length >= 2 && value[0] == '"' && value[^1] == '"' ? value[1..^1] : value;
        if (path.Length < 3 || !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] is not ('\\' or '/') ||
            path.AsSpan(2).ContainsAny(':', '"', '\0') || !Path.IsPathFullyQualified(path))
            return null;
        try
        {
            var fullPath = Path.GetFullPath(path);
            var driveType = new DriveInfo(fullPath[..3]).DriveType;
            return driveType is DriveType.Fixed or DriveType.Removable or DriveType.Ram ? fullPath : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private static CliFileKind? Inspect(string path)
    {
        try
        {
            var attributes = File.GetAttributes(path);
            if ((attributes & FileAttributes.Directory) != 0) return null;
            if ((attributes & FileAttributes.ReparsePoint) != 0) return CliFileKind.ReparseAlias;
            for (var parent = Directory.GetParent(path); parent is not null; parent = parent.Parent)
                if ((parent.Attributes & FileAttributes.ReparsePoint) != 0) return CliFileKind.ReparseAlias;
            return string.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase)
                ? CliFileKind.NativeExecutable : CliFileKind.Wrapper;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static CliFileIdentity? Fingerprint(string path)
    {
        try
        {
            if (Inspect(path) != CliFileKind.NativeExecutable) return null;
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            var size = file.Length;
            if (size is < 68 or > MaximumIdentityBytes || !HasPortableExecutableHeader(file)) return null;
            file.Position = 0;
            var changed = File.GetLastWriteTimeUtc(path);
            var digest = Convert.ToHexString(SHA256.HashData(file));
            return file.Length == size && File.GetLastWriteTimeUtc(path) == changed && Inspect(path) == CliFileKind.NativeExecutable
                ? new CliFileIdentity(size, changed, digest) : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool HasPortableExecutableHeader(FileStream file)
    {
        Span<byte> header = stackalloc byte[64];
        file.ReadExactly(header);
        if (header[0] != 'M' || header[1] != 'Z') return false;
        int offset = BinaryPrimitives.ReadInt32LittleEndian(header[60..]);
        if (offset < header.Length || offset > file.Length - 4) return false;
        file.Position = offset;
        file.ReadExactly(header[..4]);
        return header[..4].SequenceEqual("PE\0\0"u8);
    }
}
