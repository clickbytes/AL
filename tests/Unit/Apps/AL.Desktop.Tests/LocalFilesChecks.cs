using AL.Desktop;

internal static class LocalFilesChecks
{
    internal static void Run()
    {
        var root = Directory.CreateTempSubdirectory("al-files-").FullName;
        try
        {
            var folder = LocalFiles.CreateFolder(root, "sample");
            var target = LocalFiles.CreateFolder(root, "target");
            var nested = LocalFiles.CreateFolder(folder, "nested");
            var file = Path.Combine(folder, "it's zażółć.txt");
            var large = Path.Combine(folder, "large.txt");
            var binary = Path.Combine(nested, "binary");
            File.WriteAllText(large, new string('a', 100000));
            File.WriteAllText(file, "sample text");
            File.WriteAllBytes(binary, [1, 0, 3]);
            var listing = LocalFiles.Read(folder);
            Check(listing.Entries.Select(row => row.Name).SequenceEqual(["..", "nested", Path.GetFileName(file), "large.txt"]),
                "parent, folders and sorted files");
            Check(listing.Entries[0].IsParent && listing.Entries[0].Path == root, "parent directory");
            Check(LocalFiles.Preview(file) == "sample text" && LocalFiles.Preview(large).Length < 33000 &&
                LocalFiles.Preview(binary).StartsWith("Binary"), "bounded text preview");
            foreach (var name in new[] { "..", ".", @"..\escape", @"C:\escape", "bad:name", "trailing." })
            {
                try { LocalFiles.CreateFolder(folder, name); }
                catch (IOException) { continue; }
                throw new InvalidOperationException("Accepted unsafe folder name " + name);
            }
            try { LocalFiles.Read(@"\\server\share"); throw new InvalidOperationException("Accepted a network path."); }
            catch (IOException) { }

            var existing = Path.Combine(target, Path.GetFileName(file));
            File.WriteAllText(existing, "keep");
            var copy = new FileTransfer([file, large], target, Move: false).Run();
            Check(copy.Contains("1 of 2") && File.ReadAllText(existing) == "keep" &&
                File.ReadAllText(Path.Combine(target, "large.txt")) == File.ReadAllText(large), "skip conflict and continue");
            var moved = new FileTransfer([file], nested, Move: true).Run();
            Check(moved.Contains("1 of 1") && !File.Exists(file) &&
                File.ReadAllText(Path.Combine(nested, Path.GetFileName(file))) == "sample text", "move without overwrite");
            Directory.Delete(root, true);
            Console.WriteLine("PASS local file listing, preview, folder boundaries, copy conflicts and move");
        }
        catch
        {
            Console.Error.WriteLine("Files check data kept in " + root);
            throw;
        }
    }

    private static void Check(bool success, string label)
    {
        if (!success) throw new InvalidOperationException("Files check failed for " + label);
    }
}
