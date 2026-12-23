namespace AL.Discovery;

/// <summary>Finds the native executable that a package wrapper starts, without reading or running the wrapper.</summary>
public static class PackagedExecutableResolver
{
    private const int MaximumRelativeLength = 512;

    /// <summary>
    /// Probes exact paths below the wrapper's folder, most specific first. The first file that exists decides:
    /// a redirected or non-native file is refused instead of falling back to another copy.
    /// </summary>
    public static CliCandidate? Resolve(CliCandidate wrapper, IReadOnlyList<string> relativePaths)
    {
        ArgumentNullException.ThrowIfNull(wrapper);
        ArgumentNullException.ThrowIfNull(relativePaths);
        if (CliDiscovery.ManualCandidate(wrapper.ProviderId, wrapper.FullPath)
            is not { FileKind: CliFileKind.Wrapper } current) return null;
        var folder = Path.GetDirectoryName(current.FullPath)!;
        var targets = relativePaths.Select(relative => Below(folder, relative)).ToArray();
        if (targets.Contains(null)) return null;
        foreach (var target in targets)
            if (CliDiscovery.ManualCandidate(wrapper.ProviderId, target!) is { } found)
                return found.CanRequestApproval ? found : null;
        return null;
    }

    private static string? Below(string folder, string? relative)
    {
        // Windows drops trailing dots and spaces, so such a segment can name a parent folder.
        if (relative is not { Length: > 0 and <= MaximumRelativeLength } || Path.IsPathRooted(relative) ||
            relative.AsSpan().ContainsAny(':', '\0') ||
            relative.Split('\\', '/').Any(part => part.Length == 0 || part[^1] is '.' or ' ')) return null;
        var root = Path.EndsInDirectorySeparator(folder) ? folder : folder + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(root + relative);
        return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? full : null;
    }
}
