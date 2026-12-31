using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>A relative folder follows the project. An explicit drive path stays fixed.</summary>
internal static class RecipePaths
{
    internal static string? Resolve(string project, string folder)
    {
        if (!LocalLocation.Absolute(project) || LocalLocation.Resolve(project) is not { } root ||
            string.IsNullOrWhiteSpace(folder)) return null;
        if (LocalLocation.Absolute(folder)) return LocalLocation.Resolve(folder);
        if (folder.Split(['\\', '/']).Contains("..") || LocalLocation.Resolve(folder, root) is not { } full)
            return null;
        return Under(root, full) ? full : null;
    }

    internal static string Relative(string project, string full)
    {
        var root = LocalLocation.Resolve(project) ?? throw new InvalidDataException("Choose a local project folder.");
        return Under(root, full) ? Path.GetRelativePath(root, full) : full;
    }

    private static bool Under(string root, string full) =>
        string.Equals(root, full, StringComparison.OrdinalIgnoreCase) ||
        full.StartsWith(Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);

    internal static string Existing(string project, string folder)
    {
        if (Resolve(project, folder) is not { } full || !RecoveryFolder.IsAvailable(full))
            throw new InvalidDataException($"Choose an existing folder on a local fixed drive without links. Check {folder}");
        return full;
    }
}
