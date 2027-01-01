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
            Check(QuickLookReader.Load(file) is QuickText { Text: "sample text" } &&
                QuickLookReader.Load(large) is QuickText { Text.Length: <= 66000 } &&
                QuickLookReader.Load(binary) is QuickText binaryPreview && binaryPreview.Text.StartsWith("Binary"),
                "bounded text preview");
            var basket = new FileCollection();
            Check(basket.Add([file, file, binary]) == 2 && basket.Add([file]) == 0, "basket skips duplicates");
            try { basket.Add([large, Path.Combine(folder, "missing")]); throw new InvalidOperationException("Accepted missing file"); }
            catch (IOException) { }
            Check(basket.Basket.SequenceEqual([file, binary]), "failed addition does not change basket");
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
            var processed = new List<int>();
            var copy = new FileTransfer([file, large], target, Move: false).Run(processed.Add);
            Check(processed.SequenceEqual(processed.Order()) && processed[^1] == 100,
                "progress counts the skipped file too and ends with all bytes");
            Check(copy.Contains("1 of 2") && File.ReadAllText(existing) == "keep" &&
                File.ReadAllText(Path.Combine(target, "large.txt")) == File.ReadAllText(large), "skip conflict and continue");
            var moved = new FileTransfer([file], nested, Move: true).Run();
            Check(moved.Contains("1 of 1") && !File.Exists(file) &&
                File.ReadAllText(Path.Combine(nested, Path.GetFileName(file))) == "sample text", "move without overwrite");
            var copied = new FileTransfer([.. basket.Basket], target, Move: false).Run();
            Check(copied.Contains("1 of 2") && File.Exists(Path.Combine(target, "binary")), "basket skips conflicts");
            basket.Clear();
            Check(basket.Basket.Count == 0 && File.Exists(binary), "clearing basket keeps files");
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
