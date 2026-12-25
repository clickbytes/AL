using System.Text.RegularExpressions;

/// <summary>The folder of the pictures and tables, which holds the files of one run only.</summary>
internal static partial class TourFolder
{
    /// <summary>
    /// Removes the files of an earlier run, so that a view that is skipped, removed or renamed leaves no old picture.
    /// Null when the folder is ready, otherwise why it cannot be used.
    /// </summary>
    internal static string? Prepare(string directory)
    {
        var folder = Directory.CreateDirectory(directory);
        var entries = folder.GetFileSystemInfos();
        if (entries.FirstOrDefault(entry => entry is not FileInfo || !TourFile().IsMatch(entry.Name)) is { } other)
            return $"{folder.FullName} holds “{other.Name}”, which is not a file of the tour. Name an empty folder.";
        foreach (var entry in entries) entry.Delete();
        return null;
    }

    // tools/ci/tour_compare.py knows the files by the same rule.
    [GeneratedRegex(@"^(empty|live|connected)-[a-z0-9-]+\.(png|tsv)$")]
    private static partial Regex TourFile();
}
