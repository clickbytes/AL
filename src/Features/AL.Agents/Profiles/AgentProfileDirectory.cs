namespace AL.Agents;

/// <summary>
/// Decides which folders may hold an account: existing folders on a fixed local drive, reached without any
/// reparse point. It reads only attributes of the folders on the path and never looks inside the last one.
/// </summary>
public static class AgentProfileDirectory
{
    private const int MaximumLength = 4096;

    /// <summary>Checks the folder again before it is used, because it can change after it was saved.</summary>
    public static bool IsAvailable(string? path) => Normalize(path) is { } directory && Inspect(directory) == State.Real;

    /// <summary>Returns the one spelling of the path that is saved, or null when the path is not acceptable.</summary>
    internal static string? Normalize(string? path)
    {
        if (path is not { Length: >= 4 and <= MaximumLength } || !char.IsAsciiLetter(path[0]) || path[1] != ':' ||
            path[2] is not ('\\' or '/') || path.Any(char.IsControl) ||
            path.AsSpan(2).IndexOfAny(":\"<>|?*") >= 0) return null;

        var trimmed = path.Replace('/', '\\').TrimEnd('\\');
        if (trimmed.Length < 4 || trimmed[3..].Split('\\').Any(part => part.Length == 0 || part.EndsWith(' ') || part.EndsWith('.')))
            return null;
        // Also expands short (8.3) names, so that one folder is not saved under two spellings.
        return Path.GetFullPath(trimmed);
    }

    /// <summary>True when nothing is at the path and the folders that already lead to it are acceptable.</summary>
    internal static bool CanCreate(string directory) => Inspect(directory) == State.Missing;

    private enum State { Refused, Missing, Real }

    private static State Inspect(string directory)
    {
        try
        {
            var current = directory[..3];
            if (new DriveInfo(current).DriveType != DriveType.Fixed) return State.Refused;
            foreach (var part in directory[3..].Split('\\').Prepend(""))
            {
                current = Path.Combine(current, part);
                if ((File.GetAttributes(current) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) !=
                    FileAttributes.Directory) return State.Refused;
            }
            return State.Real;
        }
        catch (Exception failure) when (failure is FileNotFoundException or DirectoryNotFoundException)
        { return State.Missing; }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        { return State.Refused; }
    }
}
