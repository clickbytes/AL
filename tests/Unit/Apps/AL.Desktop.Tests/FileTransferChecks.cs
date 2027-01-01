using AL.Desktop;

// Real files in a temporary folder. A locked range of the source makes Windows fail in the middle of a copy.
internal static class FileTransferChecks
{
    private const int Large = 32 * 1024 * 1024;

    internal static void Run()
    {
        var root = Directory.CreateTempSubdirectory("al-copy-").FullName;
        try
        {
            CheckCopyKeepsEverything(LocalFiles.CreateFolder(root, "keep"));
            CheckCancel(LocalFiles.CreateFolder(root, "cancel"));
            CheckFailureInTheMiddle(LocalFiles.CreateFolder(root, "failure"));
            CheckExistingTarget(LocalFiles.CreateFolder(root, "existing"));
            CheckMove(LocalFiles.CreateFolder(root, "move"));
            CheckLongPath(root);
            Delete(root);
            Console.WriteLine("PASS safe copy: cancel, failure in the middle, existing target, move and no leftovers");
        }
        catch
        {
            Console.Error.WriteLine("File transfer check data kept in " + root);
            throw;
        }
    }

    private static void CheckCopyKeepsEverything(string folder)
    {
        var (source, target) = Folders(folder);
        var file = Write(source, "dated.bin", 100_000);
        File.SetLastWriteTimeUtc(file, new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc));
        File.SetAttributes(file, FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.Archive);
        var reference = Path.Combine(folder, "reference.bin");
        File.Copy(file, reference);
        var empty = Write(source, "empty", 0);
        var percent = new List<int>();

        var result = new FileTransfer([file, empty], target, Move: false).Run(percent.Add);

        var copy = Path.Combine(target, "dated.bin");
        Require(result.StartsWith("Copied 2 of 2", StringComparison.Ordinal) && Same(file, copy), "content");
        Require(File.GetAttributes(copy) == File.GetAttributes(reference) &&
            File.GetLastWriteTimeUtc(copy) == File.GetLastWriteTimeUtc(reference),
            "attributes and time as File.Copy keeps them");
        Require(percent.SequenceEqual(percent.Order()) && percent[^1] == 100, "percent of the bytes, up to all");
        Only(target, "dated.bin", "empty");
    }

    private static void CheckCancel(string folder)
    {
        var (source, target) = Folders(folder);
        var large = Write(source, "large.bin", Large);
        var small = Write(source, "small.bin", 10);

        using var stop = new CancellationTokenSource();
        long seen = 0;
        try
        {
            SafeFileCopy.Copy(large, Path.Combine(target, "large.bin"), bytes =>
            {
                seen = bytes;
                if (bytes > 0) stop.Cancel();
            }, stop.Token);
            throw new InvalidOperationException("A cancelled copy ended normally.");
        }
        catch (OperationCanceledException) { }
        Require(seen is > 0 and < Large, "cancelled in the middle");
        Only(target);

        using var during = new CancellationTokenSource();
        var result = new FileTransfer([large, small], target, Move: false)
            .Run(percent => { if (percent > 0) during.Cancel(); }, during.Token);
        Require(result.StartsWith("Cancelled. Copied 0 of 2", StringComparison.Ordinal), "cancel stops the transfer");
        Only(target);

        using var between = new CancellationTokenSource();
        result = new FileTransfer([small, large], target, Move: true) { Rename = (_, _) => false }
            .Run(percent => { if (File.Exists(Path.Combine(target, "small.bin"))) between.Cancel(); }, between.Token);
        Require(result.StartsWith("Cancelled. Moved 1 of 2", StringComparison.Ordinal) && File.Exists(large) &&
            !File.Exists(small), "a finished file stays moved, the next one stays where it was");
        Only(target, "small.bin");
    }

    private static void CheckFailureInTheMiddle(string folder)
    {
        var (source, target) = Folders(folder);
        var large = Write(source, "large.bin", Large);
        var small = Write(source, "small.bin", 10);
        using (var locked = new FileStream(large, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            locked.Lock(Large / 2, 4096);
            long seen = 0;
            Fails<IOException>(() =>
                SafeFileCopy.Copy(large, Path.Combine(target, "large.bin"), bytes => seen = bytes));
            Require(seen is > 0 and < Large, "failed in the middle");
            Only(target);

            var result = new FileTransfer([large, small], target, Move: true) { Rename = (_, _) => false }.Run();
            Require(result.StartsWith("Moved 1 of 2", StringComparison.Ordinal) && result.Contains("large.bin") &&
                File.Exists(large), "a failed move keeps its source and the next file goes on");
            Only(target, "small.bin");
        }

        Fails<InvalidDataException>(() => SafeFileCopy.Copy(large, Path.Combine(target, "large.bin"),
            _ => throw new InvalidDataException("progress")));
        Only(target, "small.bin");
    }

    private static void CheckExistingTarget(string folder)
    {
        var (source, target) = Folders(folder);
        var file = Write(source, "same.txt", 10);
        var existing = Path.Combine(target, "same.txt");
        File.WriteAllText(existing, "keep");

        foreach (var move in new[] { false, true })
        {
            var result = new FileTransfer([file], target, move).Run();
            Require(result.Contains("already exists") && File.Exists(file) && File.ReadAllText(existing) == "keep",
                "an existing file is skipped");
        }
        Fails<IOException>(() => SafeFileCopy.Copy(file, existing));
        Require(File.ReadAllText(existing) == "keep", "the copy itself never replaces");
        Only(target, "same.txt");

        // A file that appears while the copy runs stays as it is.
        var late = Path.Combine(target, "late.txt");
        Fails<IOException>(() => SafeFileCopy.Copy(file, late, _ => File.WriteAllText(late, "first")));
        Require(File.ReadAllText(late) == "first", "a file that appeared meanwhile is not replaced");
        Only(target, "late.txt", "same.txt");
    }

    private static void CheckMove(string folder)
    {
        var (source, target) = Folders(folder);
        var renamed = Write(source, "renamed.bin", 1000);
        var across = Write(source, "across.bin", 100_000);
        File.SetAttributes(across, FileAttributes.ReadOnly);
        var written = File.GetLastWriteTimeUtc(across);
        var content = File.ReadAllBytes(across);

        var result = new FileTransfer([renamed], target, Move: true).Run();
        Require(result.StartsWith("Moved 1 of 1", StringComparison.Ordinal) && !File.Exists(renamed), "rename");

        result = new FileTransfer([across], target, Move: true) { Rename = (_, _) => false }.Run();
        var moved = Path.Combine(target, "across.bin");
        Require(result.StartsWith("Moved 1 of 1", StringComparison.Ordinal) && !File.Exists(across) &&
            File.ReadAllBytes(moved).SequenceEqual(content) && File.GetLastWriteTimeUtc(moved) == written &&
            File.GetAttributes(moved).HasFlag(FileAttributes.ReadOnly), "a read-only file moves between volumes");

        var held = Write(source, "held.bin", 10);
        using (new FileStream(held, FileMode.Open, FileAccess.Read, FileShare.Read))
            result = new FileTransfer([held], target, Move: true) { Rename = (_, _) => false }.Run();
        Require(result.StartsWith("Moved 0 of 1", StringComparison.Ordinal) &&
            result.Contains("the original could not be removed") && File.Exists(held) &&
            Same(held, Path.Combine(target, "held.bin")), "a source in use stays, beside its whole copy");
        Only(target, "across.bin", "held.bin", "renamed.bin");
    }

    private static void CheckLongPath(string root)
    {
        var deep = root;
        while (deep.Length < 300) deep = Path.Combine(deep, new string('d', 50));
        Directory.CreateDirectory(deep);
        var file = Write(deep, "long.bin", 10);
        SafeFileCopy.Copy(file, Path.Combine(deep, "copy.bin"));
        Require(SafeFileCopy.TryRename(Path.Combine(deep, "copy.bin"), Path.Combine(deep, "moved.bin")) &&
            Same(file, Path.Combine(deep, "moved.bin")), "paths longer than 260 characters");
    }

    private static (string Source, string Target) Folders(string folder) =>
        (LocalFiles.CreateFolder(folder, "source"), LocalFiles.CreateFolder(folder, "target"));

    private static string Write(string folder, string name, int length)
    {
        var path = Path.Combine(folder, name);
        var content = new byte[length];
        new Random(length).NextBytes(content);
        File.WriteAllBytes(path, content);
        return path;
    }

    private static bool Same(string first, string second) =>
        File.ReadAllBytes(first).AsSpan().SequenceEqual(File.ReadAllBytes(second));

    // The target folder holds these files and nothing else, so no temporary file stayed.
    private static void Only(string folder, params string[] names) => Require(
        Directory.GetFileSystemEntries(folder).Select(Path.GetFileName).Order(StringComparer.Ordinal)
            .SequenceEqual(names), "no leftovers, expected " + string.Join(", ", names));

    private static void Delete(string root)
    {
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(root, true);
    }

    private static void Fails<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException("Expected " + typeof(T).Name);
    }

    private static void Require(bool ok, string description)
    {
        if (!ok) throw new InvalidOperationException("File transfer check failed at " + description);
    }
}
