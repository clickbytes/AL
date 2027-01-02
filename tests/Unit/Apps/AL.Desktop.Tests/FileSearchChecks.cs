using AL.Desktop;

internal static class FileSearchChecks
{
    internal static void Run()
    {
        var root = Directory.CreateTempSubdirectory("al-file-search-").FullName;
        try
        {
            var a = LocalFiles.CreateFolder(root, "first");
            var b = LocalFiles.CreateFolder(root, "second");
            var bin = LocalFiles.CreateFolder(root, "bin");
            var file = Path.Combine(a, "App.config");
            var duplicate = Path.Combine(b, "App.config");
            File.WriteAllText(file, "ALPHA = zażółć");
            File.WriteAllText(duplicate, "alpha = different");
            File.WriteAllText(Path.Combine(bin, "ignored.log"), "ALPHA");
            File.WriteAllBytes(Path.Combine(root, "binary"), [0, 65, 76, 80, 72, 65]);
            File.WriteAllText(Path.Combine(root, "large"), "ALPHA" + new string('x', FileSearch.ContentLimit));
            var hidden = Path.Combine(root, "invisible.txt");
            File.WriteAllText(hidden, "ALPHA");
            File.SetAttributes(hidden, FileAttributes.Hidden);

            var names = new FileQuery("A?p.*", true);
            Check(Search(names).Select(e => e.Path).ToHashSet().SetEquals([file, duplicate]), "duplicate names retain paths");
            Check(Search(names with { Subfolders = false }).Length == 0, "current folder only");
            Check(Search(names with { Exclude = "fi*;bin" }).Single().Path == duplicate, "prune excluded subtrees");
            Check(Search(names with { Text = "invisible", Hidden = true }).Single().Path == hidden, "hidden toggle");
            var text = new FileQuery("alpha", true, true, Exclude: "bin");
            Check(Search(text).Length == 2, "ignore hidden, excluded, binary and oversized content");
            Check(Search(text with { MatchCase = true }).Single().Path == duplicate, "case sensitive");
            Check(Search(text with { Text = @"^alpha\s+=\s+zaż", Pattern = true }).Single().Path == file, "UTF-8 regex");
            Check(Search(text with { Minimum = "2" }).Length == 0, "minimum KiB");
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-7));
            Check(Search(names with { Days = "2" }).Single().Path == duplicate, "recent files only");
            var failed = new List<FileSearchBatch>();
            new FileSearch().Run(root, names with { Text = "(", Pattern = true }, failed.Add, default);
            Check(failed.Count == 1 && failed[0].End is not null and not "Done", "invalid regex shown");

            using var cancel = new CancellationTokenSource();
            cancel.Cancel();
            try
            {
                new FileSearch().Run(root, names, _ => throw new InvalidOperationException("Stale delivery"), cancel.Token);
                throw new InvalidOperationException("Ignored cancellation");
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }

            var marks = new FileMarks();
            var folder = new FileEntry(a, true);
            var cursor = new FileEntry(duplicate, false);
            marks.Set(folder, true);
            marks.Set(new(root, true, IsParent: true), true);
            Check(marks.Count == 1 && marks.Hidden([cursor]) == 1, "hidden marks and parent exclusion");
            Check(marks.Selection([folder, cursor], cursor, true).Length == 0, "a folder mark cannot select a file");
            Check(marks.Selection([folder, cursor], cursor, false).SequenceEqual([a]), "folder transfer");
            var history = new FileHistory();
            var source = new FileVisit(root, file, null, [], names, Search(names), "Done", FileOrder.Name, false, false, false);
            history.Request(a, select: file);
            string? selected = null;
            history.Arrive(a, source, ref selected);
            Check(selected == file && history.Previous == source, "reveal selects match");
            history.Request(root, -1);
            history.Cancel();
            Check(history.Previous == source, "failed navigation keeps search");
            history.Request(root, -1);
            Check(history.Arrive(root, source with { Folder = a, Query = null }, ref selected) == source &&
                history.Next?.Folder == a, "back to results with cursor, forward to folder");
            CheckTabs(source with { Marks = [a] }, b);
            Directory.Delete(root, true);
            Console.WriteLine("PASS bounded file search, hidden marks, reveal and history");
        }
        catch
        {
            Console.Error.WriteLine("Search fixture retained at " + root);
            throw;
        }

        FileEntry[] Search(FileQuery query)
        {
            var pages = new List<FileSearchBatch>();
            new FileSearch().Run(root, query, pages.Add, default);
            Check(pages.Last().End == "Done", "search ended unexpectedly");
            return [.. pages.SelectMany(page => page.Matches)];
        }
    }

    private static void CheckTabs(FileVisit first, string other)
    {
        var tabs = new FileTabs();
        var originalHistory = tabs.History;
        Check(tabs.Count == 1 && tabs.Request(first.Folder, close: true) is null, "one implicit folder tab");
        Check(tabs.Request(first.Folder) == first.Folder && tabs.Count == 1, "new tab waits for a successful read");
        tabs.Cancel();
        Check(tabs.Count == 1 && tabs.Active == 0, "failed tab creation");
        tabs.Request(first.Folder);
        var clean = tabs.Arrive(first.Folder, first);
        Check(clean is { Query: null, Marks.Length: 0 } && tabs.Count == 2 && tabs.Active == 1 &&
            tabs.History != originalHistory, "new tab gets its own state");
        var second = clean! with { Folder = other, Cursor = null };
        tabs.Adopt(other, clean);
        Check(tabs.History.Previous == clean, "adopting a dock folder preserves navigation");
        Check(tabs.Request(other, 0) == first.Folder && tabs.Active == 1, "switch waits for the selected folder");
        tabs.Cancel();
        Check(tabs.Active == 1 && tabs.Count == 2, "an unreadable tab keeps the previous selection");
        tabs.Request(other, 0);
        Check(tabs.Arrive(first.Folder, second) == first && tabs.History == originalHistory,
            "returning restores cursor, marks, search and history");
        Check(tabs.Request(first.Folder, close: true) == other && tabs.Count == 2, "closing waits for the neighbour");
        Check(tabs.Arrive(other, first) == second && tabs.Count == 1 && tabs.Active == 0 &&
            tabs.History.Previous == clean, "close selects the other folder and restores its history");
        for (var n = 1; n < FileTabs.Limit; n++)
        {
            tabs.Request(other);
            tabs.Arrive(other, second);
        }
        Check(tabs.Count == FileTabs.Limit && tabs.Request(other) is null, "bounded tab count");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
