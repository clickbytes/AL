namespace AL.Desktop;

/// <summary>A snapshot for transfers and comparisons. A link makes its whole tree ineligible.</summary>
internal sealed record LocalTree(string Root, LocalTree.Item[] Items)
{
    internal sealed record Item(string Relative, bool Folder, long Size, DateTime ModifiedUtc)
    {
        internal void Check(string root)
        {
            var path = Path.Combine(root, Relative);
            if (Folder) LocalFiles.CheckFolder(path);
            else
            {
                LocalFiles.CheckFile(path);
                var file = new FileInfo(path);
                if (file.Length != Size || file.LastWriteTimeUtc != ModifiedUtc)
                    throw new IOException($"The source changed: {path}");
            }
        }
    }

    internal static LocalTree Read(string root, CancellationToken stop)
    {
        LocalFiles.CheckFolder(root);
        var items = new List<Item>();
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.TryPop(out var folder))
        {
            stop.ThrowIfCancellationRequested();
            LocalFiles.CheckFolder(folder);
            foreach (var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos())
            {
                stop.ThrowIfCancellationRequested();
                CheckName(entry.Name);
                if ((entry.Attributes & (FileAttributes.ReparsePoint | FileAttributes.System)) != 0)
                    throw new IOException($"Cannot include links or system entries: {entry.FullName}");
                var relative = Path.GetRelativePath(root, entry.FullName);
                if (!paths.Add(relative)) throw new IOException($"Duplicate name: {relative}");
                items.Add(new(relative, entry is DirectoryInfo, entry is FileInfo file ? file.Length : 0,
                    entry.LastWriteTimeUtc));
                if (entry is DirectoryInfo) pending.Push(entry.FullName);
            }
        }
        return new(root, [.. items]);
    }

    internal static string Rename(FileEntry entry, string name)
    {
        if (entry.IsParent || Path.GetDirectoryName(entry.Path) is not { } parent)
            throw new IOException("Choose a file or folder to rename.");
        CheckName(name);
        if (entry.IsFolder) LocalFiles.CheckFolder(entry.Path);
        else LocalFiles.CheckFile(entry.Path);
        var target = Path.Combine(parent, name);
        if (target == entry.Path) return target;
        if (!string.Equals(target, entry.Path, StringComparison.OrdinalIgnoreCase) && Path.Exists(target))
            throw new IOException($"A file or folder named {name} already exists.");
        if (!SafeFileCopy.TryRename(entry.Path, target)) throw new IOException("Choose a name in the same folder.");
        return target;
    }

    internal static void CheckName(string name)
    {
        var stem = name.Split('.', 2)[0].TrimEnd().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(name) || name.EndsWith(' ') || name.EndsWith('.') ||
            name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            stem is "AUX" or "NUL" or "CON" or "PRN" or "CONIN$" or "CONOUT$" ||
            stem.Length == 4 && (stem[..3] is "COM" or "LPT") && "123456789¹²³".Contains(stem[3]))
            throw new IOException($"Choose a single valid local name: {name}");
    }
}
