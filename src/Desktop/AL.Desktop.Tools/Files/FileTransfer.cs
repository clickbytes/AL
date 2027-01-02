namespace AL.Desktop;

internal sealed record FileTransfer(string[] Sources, string Destination, bool Move)
{
    internal bool AllowFolders { get; init; } = true;
    internal IReadOnlySet<string>? ExpectedFolders { get; init; }
    internal string Action => Move ? "Move" : "Copy";
    private string[] Conflicts { get; init; } = [];

    // Keep exclusions fixed even if the destination changes while the user reviews the question.
    // Plan still validates each approved source and its destination when the queue reaches it.
    internal FileTransfer Review()
    {
        LocalFiles.CheckFolder(Destination);
        var duplicates = DuplicateNames(Sources);
        var allowed = new List<string>();
        var conflicts = new List<string>();
        foreach (var path in Sources)
        {
            var name = Path.GetFileName(path);
            if (duplicates.Contains(name) || Path.Exists(Path.Combine(Destination, name))) conflicts.Add(path);
            else allowed.Add(path);
        }
        if (allowed.Count == 0)
            throw new IOException($"Nothing to {Action.ToLowerInvariant()}. No available names in {Destination}.");
        return this with { Sources = [.. allowed], Conflicts = [.. conflicts] };
    }

    private static HashSet<string> DuplicateNames(string[] sources) =>
        sources.GroupBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);

    internal string Question => $"{Action} {Sources.Length} item(s) to\n{Destination}\n\n" +
        (AllowFolders ? "Folders include their contents. " : "Only regular files are copied. ") +
        "Existing names and links will be skipped.\n\n" +
        (Conflicts.Length == 0 ? "" : $"Skipped due to name conflicts · {Conflicts.Length}\n" +
            string.Join("\n", Conflicts) + "\n\nIncluded\n") +
        string.Join("\n", Sources.Select(path => ExpectedFolders is null ? path :
            ExpectedFolders.Contains(path) ? $"[Folder]  {path}" : $"[File]  {path}"));

    /// <summary>Renames within a volume. Checks replace it to reach the move between volumes.</summary>
    internal Func<string, string, bool> Rename { get; init; } = SafeFileCopy.TryRename;

    private sealed record Source(string Path, string Target, long Size, LocalTree? Tree = null,
        string? Refusal = null, DateTime ModifiedUtc = default);

    /// <summary>Never overwrite. Report partial success so a later failure cannot hide an earlier move.</summary>
    internal string Run(Action<int>? percent = null, CancellationToken cancellation = default)
    {
        var completed = 0;
        var handled = 0;
        var skipped = 0;
        var failed = 0;
        string? reason = null;
        try
        {
            cancellation.ThrowIfCancellationRequested();
            LocalFiles.CheckFolder(Destination);
            var plan = Plan(cancellation);
            var progress = new TransferProgress(plan.Select(item => item.Size).ToArray(), percent);
            foreach (var item in plan)
            {
                cancellation.ThrowIfCancellationRequested();
                if (item.Refusal is { } refusal)
                {
                    skipped++;
                    reason ??= $"{item.Path} — {refusal}";
                }
                else
                {
                    try
                    {
                        Transfer(item, bytes => progress.Within(handled, bytes), cancellation);
                        completed++;
                    }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                    {
                        failed++;
                        reason ??= $"{item.Path} — {error.Message}";
                    }
                }
                progress.Finished(handled++);
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            // Completed roots stay committed. Report the exact count below.
        }
        var result = $"{(Move ? "Moved" : "Copied")} {completed} of {Sources.Length} to {Destination}.";
        if (handled < Sources.Length) result = "Cancelled. " + result;
        return reason is null ? result : $"{result} Skipped {skipped}, failed {failed}. {reason}";
    }

    private Source[] Plan(CancellationToken stop)
    {
        var sources = Sources.Select(Path.TrimEndingDirectorySeparator).ToArray();
        var names = DuplicateNames(sources);
        var selected = sources.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var overlaps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in sources)
        {
            stop.ThrowIfCancellationRequested();
            for (var parent = Path.GetDirectoryName(source); parent is not null; parent = Path.GetDirectoryName(parent))
                if (selected.Contains(parent))
                {
                    overlaps.Add(source);
                    overlaps.Add(parent);
                }
        }
        return sources.Select(path => Prepare(path, names.Contains(Path.GetFileName(path)), overlaps.Contains(path), stop)).ToArray();
    }

    private Source Prepare(string path, bool duplicate, bool overlaps, CancellationToken stop)
    {
        stop.ThrowIfCancellationRequested();
        try
        {
            if (duplicate) throw new IOException("Multiple sources have the same destination name.");
            if (overlaps) throw new IOException("A folder and its contents were selected together.");
            var name = Path.GetFileName(path);
            LocalTree.CheckName(name);
            LocalFiles.CheckFolder(Path.GetDirectoryName(path) ?? "");
            var target = Path.Combine(Destination, name);
            if (Path.Exists(target)) throw new IOException($"{name} already exists in the destination.");
            var folder = (File.GetAttributes(path) & FileAttributes.Directory) != 0;
            if (ExpectedFolders is not null && folder != ExpectedFolders.Contains(path))
                throw new IOException("The item type changed after the review.");
            if (!folder)
            {
                LocalFiles.CheckFile(path);
                var file = new FileInfo(path);
                return new(path, target, file.Length, ModifiedUtc: file.LastWriteTimeUtc);
            }

            if (!AllowFolders) throw new IOException("Only files may be copied from the basket.");
            var relative = Path.GetRelativePath(path, Destination);
            if (!Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(@"..\", StringComparison.Ordinal))
                throw new IOException("Choose a destination outside the source folder.");
            var tree = LocalTree.Read(path, stop);
            return new(path, target, tree.Items.Sum(item => item.Size), tree);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new(path, "", 0, Refusal: error.Message);
        }
    }

    private static void CheckOriginal(Source source)
    {
        LocalFiles.CheckFile(source.Path);
        var file = new FileInfo(source.Path);
        if (file.Length != source.Size || file.LastWriteTimeUtc != source.ModifiedUtc)
            throw new IOException("The source changed after it was selected.");
    }

    private void Transfer(Source source, Action<long> copied, CancellationToken stop)
    {
        LocalFiles.CheckFolder(Destination);
        if (source.Tree is null) CheckOriginal(source);
        else LocalFiles.CheckFolder(source.Path);
        if (Move && Rename(source.Path, source.Target)) return;
        stop.ThrowIfCancellationRequested();
        if (source.Tree is { } tree) SafeFolderCopy.Copy(tree, source.Target, copied, stop);
        else SafeFileCopy.Copy(source.Path, source.Target, copied, stop);
        if (!Move) return;
        try
        {
            if (source.Tree is { } originals) SafeFolderCopy.RemoveOriginals(originals);
            else
            {
                CheckOriginal(source);
                SafeFileCopy.Remove(source.Path);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new IOException("copied, but the original could not be removed: " + error.Message, error);
        }
    }
}
