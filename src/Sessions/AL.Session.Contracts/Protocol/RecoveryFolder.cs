namespace AL.Session.Contracts;

public static class RecoveryFolder
{
    public static bool IsAvailable(string? path)
    {
        if (!OperatingSystem.IsWindows() || path is not { Length: >= 3 and <= 4096 } ||
            !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] is not ('\\' or '/') ||
            path.Any(char.IsControl) || path.AsSpan(2).IndexOfAny(":\"<>|?*") >= 0) return false;

        var firstDirectory = path.Replace('/', '\\').TrimEnd('\\');
        var parts = firstDirectory.Length > 2 ? firstDirectory[3..].Split('\\') : [];
        if (parts.Any(part => part.Length == 0 || part.EndsWith(' ') || part.EndsWith('.'))) return false;

        try
        {
            var directory = $"{path[0]}:\\";
            if (new DriveInfo(directory).DriveType != DriveType.Fixed || !IsRealDirectory(directory)) return false;
            foreach (var part in parts)
            {
                directory = Path.Combine(directory, part);
                if (!IsRealDirectory(directory)) return false;
            }
            return true;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    private static bool IsRealDirectory(string path) =>
        (File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) == FileAttributes.Directory;
}
