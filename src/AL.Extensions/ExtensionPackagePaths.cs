namespace AL.Extensions;

internal static class ExtensionPackagePaths
{
    internal static string ValidateRoot(string packageRoot)
    {
        if (string.IsNullOrWhiteSpace(packageRoot) || !Path.IsPathFullyQualified(packageRoot))
            throw InvalidPath();
        try
        {
            var root = new DirectoryInfo(Path.GetFullPath(packageRoot));
            for (var directory = root; directory is not null; directory = directory.Parent)
                CheckEntry(directory.FullName, directory: true);
            return root.FullName;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw InvalidPath();
        }
    }

    internal static string RequireFile(string root, string? relative)
    {
        if (relative is not { Length: > 0 and <= 512 }) throw InvalidPath();
        var segments = relative.Split('/');
        if (segments.Length > 16 || segments.Any(segment => !ValidSegment(segment))) throw InvalidPath();

        var resolved = root;
        try
        {
            for (var index = 0; index < segments.Length; index++)
            {
                resolved = Path.Combine(resolved, segments[index]);
                CheckEntry(resolved, directory: index < segments.Length - 1);
            }
            return resolved;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw InvalidPath();
        }
    }

    private static void CheckEntry(string path, bool directory)
    {
        var attributes = File.GetAttributes(path);
        if ((attributes & FileAttributes.ReparsePoint) != 0 || ((attributes & FileAttributes.Directory) != 0) != directory)
            throw InvalidPath();
    }

    private static bool ValidSegment(string segment)
    {
        if (segment.Length == 0 || !char.IsAsciiLetterOrDigit(segment[0]) || segment.EndsWith('.') ||
            segment.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not ('.' or '-' or '_')))
            return false;
        var device = segment.Split('.', 2)[0].ToUpperInvariant();
        return device is not ("CON" or "PRN" or "AUX" or "NUL") &&
            !(device.Length == 4 && device[3] is >= '0' and <= '9' && device[..3] is "COM" or "LPT");
    }

    private static ExtensionManifestException InvalidPath() =>
        new(ExtensionManifestError.InvalidPath, "Extension paths must identify files inside a package without links.");
}
