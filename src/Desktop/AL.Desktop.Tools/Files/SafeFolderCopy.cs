using System.Diagnostics;

namespace AL.Desktop;

/// <summary>Publish a complete folder by renaming a sibling. Never merge with an existing tree.</summary>
internal static class SafeFolderCopy
{
    internal static void Copy(LocalTree tree, string target, Action<long> copied, CancellationToken stop)
    {
        var parent = Path.GetDirectoryName(target)!;
        LocalFiles.CheckFolder(parent);
        var stage = LocalFiles.CreateFolder(parent, $"~al-copy-{Guid.NewGuid():N}.tmp");
        int created = 0;
        long bytes = 0;
        try
        {
            foreach (var item in tree.Items)
            {
                stop.ThrowIfCancellationRequested();
                item.Check(tree.Root);
                var path = Path.Combine(stage, item.Relative);
                LocalFiles.CheckFolder(Path.GetDirectoryName(path)!);
                if (item.Folder) LocalFiles.CreateFolder(Path.GetDirectoryName(path)!, Path.GetFileName(path));
                else
                {
                    SafeFileCopy.Copy(Path.Combine(tree.Root, item.Relative), path,
                        count => copied(bytes + count), stop);
                    bytes += item.Size;
                }
                created++;
            }
            stop.ThrowIfCancellationRequested();
            LocalFiles.CheckFolder(stage);
            Directory.Move(stage, target);
        }
        catch
        {
            Discard(stage, tree.Items, created);
            throw;
        }
    }

    /// <summary>Only the enumerated originals may go. A changed or newly added file must survive.</summary>
    internal static void RemoveOriginals(LocalTree tree)
    {
        foreach (var item in tree.Items) item.Check(tree.Root);
        for (var i = tree.Items.Length - 1; i >= 0; i--)
            Remove(tree.Root, tree.Items[i]);
        LocalFiles.CheckFolder(tree.Root);
        Directory.Delete(tree.Root);
    }

    private static void Remove(string root, LocalTree.Item item)
    {
        item.Check(root);
        var path = Path.Combine(root, item.Relative);
        if (item.Folder) Directory.Delete(path);
        else SafeFileCopy.Remove(path);
    }

    private static void Discard(string stage, LocalTree.Item[] items, int created)
    {
        // Only remove paths this operation created. Never recurse into an unexpected entry.
        for (var i = created - 1; i >= 0; i--)
        {
            try
            {
                var path = Path.Combine(stage, items[i].Relative);
                if (items[i].Folder)
                {
                    LocalFiles.CheckFolder(path);
                    Directory.Delete(path);
                }
                else
                {
                    LocalFiles.CheckFile(path);
                    SafeFileCopy.Remove(path);
                }
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning("Could not remove a staged item: {0}", failure.Message);
            }
        }
        try
        {
            LocalFiles.CheckFolder(stage);
            Directory.Delete(stage);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("Could not remove a staging folder: {0}", failure.Message);
        }
    }
}
