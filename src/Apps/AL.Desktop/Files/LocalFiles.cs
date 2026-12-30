using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed record FileEntry(string Path, bool IsFolder, long Size = 0, bool IsParent = false)
{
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
        var options = new EnumerationOptions
        {
            AttributesToSkip = FileAttributes.System | FileAttributes.ReparsePoint,
            IgnoreInaccessible = false
        };
        foreach (var item in directory.EnumerateFileSystemInfos("*", options))
            entries.Add(item is FileInfo file ? new(file.FullName, false, file.Length) : new(item.FullName, true));
        return new(Path.TrimEndingDirectorySeparator(directory.FullName), entries.OrderByDescending(row => row.IsParent)
            .ThenByDescending(row => row.IsFolder).ThenBy(row => row.Name, StringComparer.OrdinalIgnoreCase).ToArray());
    }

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

    internal static string Preview(string path)
    {
        CheckFile(path);
        const int limit = 32 * 1024;
        using var reader = File.OpenText(path);
        var buffer = new char[limit + 1];
        var length = reader.ReadBlock(buffer, 0, buffer.Length);
        if (Array.IndexOf(buffer, '\0', 0, length) >= 0) return "Binary file. Text preview is unavailable.";
        if (length == 0) return "Empty file";
        return length > limit ? new string(buffer, 0, limit) + "\n… Preview limited to 32K characters."
            : new string(buffer, 0, length);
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
