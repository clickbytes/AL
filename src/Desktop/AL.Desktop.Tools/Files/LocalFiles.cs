using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed record FileEntry(string Path, bool IsFolder, long Size = 0, bool IsParent = false)
{
    internal bool Hidden { get; init; }
    internal int MatchLine { get; init; }
    internal DateTime ModifiedUtc { get; init; }
    internal string Name => IsParent ? ".." : System.IO.Path.GetFileName(Path);
    public override string ToString() => Name;
}

internal sealed record FolderListing(string Folder, FileEntry[] Entries);

/// <summary>Fixed local drives only. A terminal's suggested folder may come from arbitrary program output.</summary>
internal static class LocalFiles
{
    internal static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    internal static FolderListing Read(string folder)
    {
        CheckFolder(folder);
        var directory = new DirectoryInfo(folder);
        var entries = new List<FileEntry>();
        if (directory.Parent is { } parent) entries.Add(new(parent.FullName, true, IsParent: true));
        foreach (var item in Children(directory)) entries.Add(Describe(item));
        return new(Path.TrimEndingDirectorySeparator(directory.FullName), entries.OrderByDescending(row => row.IsParent)
            .ThenByDescending(row => row.IsFolder).ThenBy(row => row.Name, StringComparer.OrdinalIgnoreCase).ToArray());
    }

    internal static IEnumerable<FileSystemInfo> Children(DirectoryInfo folder) =>
        folder.EnumerateFileSystemInfos("*", new EnumerationOptions
        {
            AttributesToSkip = FileAttributes.System | FileAttributes.ReparsePoint,
            IgnoreInaccessible = false
        });

    internal static FileEntry Describe(FileSystemInfo item) =>
        new(item.FullName, item is DirectoryInfo, item is FileInfo file ? file.Length : 0)
        {
            Hidden = (item.Attributes & FileAttributes.Hidden) != 0,
            ModifiedUtc = item.LastWriteTimeUtc
        };

    internal static void CheckFolder(string folder)
    {
        if (!RecoveryFolder.IsAvailable(folder))
            throw new IOException("Choose an existing folder on a local fixed drive, without links.");
    }

    internal static void CheckFile(string path)
    {
        CheckFolder(Path.GetDirectoryName(path) ?? "");
        if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
            throw new IOException("Choose a regular file.");
    }

    internal static string CreateFolder(string folder, string name)
    {
        CheckFolder(folder);
        if (string.IsNullOrWhiteSpace(name) || name.EndsWith('.') || name.EndsWith(' ') ||
            name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new IOException("Enter a single folder name.");
        var path = Path.Combine(folder, name);
        if (Path.Exists(path)) throw new IOException("This name is already in use.");
        return Directory.CreateDirectory(path).FullName;
    }
}
