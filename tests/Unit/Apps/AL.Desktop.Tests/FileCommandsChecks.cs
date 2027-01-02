using AL.Desktop;

internal static class FileCommandsChecks
{
    internal static async Task RunAsync()
    {
        var entry = new FileEntry("left/file.txt", false);
        var context = new FileContext("left", "right", true, entry);
        var focused = context;
        FileAction? ran = null;
        var availability = new FileAvailability(null, null, null, "No account", null);
        var actions = FileCommands.For(context, availability, action =>
        {
            ran = action;
            return Task.CompletedTask;
        }, () => focused == context).ToArray();

        Check(actions.Length == 14 && actions.All(c => c.Category == PaletteCategory.Files), "file commands");
        Check(actions.Single(c => c.Id == "files.rename").Shortcut == "F2" &&
            actions.Single(c => c.Id == "files.properties").Shortcut == "Alt+P", "file operation shortcuts");
        await CheckResultsAsync(availability);
        CheckDrafts();
        CheckGitBadges();
        Check(actions.Single(c => c.Id == "files.terminal").Target == "left" &&
            actions.Single(c => c.Id == "files.copypath").Target == entry.Path, "folder and file targets");
        var child = context with { Row = new FileEntry("left/child", true) };
        Check(child.Here == "left/child" && child.PathToCopy == child.Here, "selected folder");
        var parent = context with { OnLeft = false, Row = new FileEntry("parent", true, IsParent: true) };
        Check(parent.Here == "right" && parent.PathToCopy == "right", "parent row keeps active folder");
        var single = FileCommands.For(child with { Right = null }, availability, _ => Task.CompletedTask, () => true).ToArray();
        Check(single.Length == 12 && single.Single(c => c.Id == "files.both").UnavailableReason is not null &&
            single.Single(c => c.Id == "files.compare").UnavailableReason is not null,
            "no preview of a folder or paired launch with a missing panel");

        var palette = new PaletteState();
        var global = new WorkspaceCommand("Copy path", "", () => Task.CompletedTask);
        palette.Open([global]);
        palette.Filter("");
        await palette.ExecuteAsync(global, palette.Close);
        palette.Open([global, .. actions]);
        palette.Filter("");
        Check(palette.Headings[0] == "Files" && palette.Results.Length == PaletteOrder.Limit &&
            palette.Results.All(command => command.Category == PaletteCategory.Files),
            "the first page of a long Files menu stays contextual");
        palette.Filter("start agent here");
        await palette.ExecuteAsync(actions.Single(c => c.Id == "files.agent"), palette.Close);
        Check(ran is null, "disabled agent");
        palette.Filter("copy path");
        Check(palette.Results.First().Id == "files.copypath", "context wins an equal search rank");
        await palette.ExecuteAsync(palette.Results.First(), palette.Close);
        Check(ran == FileAction.CopyPath, "context dispatch");
        var compact = actions.Take(PaletteOrder.Limit - 1).ToArray();
        palette.Open([global, .. compact]);
        palette.Filter("");
        Check(palette.Results.Length == compact.Length + 1 && palette.Headings[0] == "Files" &&
            palette.Headings[compact.Length] == "Recent",
            "recent context command appears only in Files");
        var refused = false;
        focused = child;
        await palette.ExecuteAsync(actions[0], palette.Close, () => refused = true);
        Check(refused && ran == FileAction.CopyPath, "changed cursor invalidates a listed command");
        Console.WriteLine("PASS Files targets, availability, palette order and stale cursor");
    }

    private static async Task CheckResultsAsync(FileAvailability availability)
    {
        var path = Path.Combine("root", "nested", "Example.csproj");
        var result = new FileContext("root", "right", true, new(path, false), Recursive: true);
        var called = false;
        var commands = FileCommands.For(result, availability, _ =>
        {
            called = true;
            return Task.CompletedTask;
        }, () => true).ToArray();
        Check(result.Here == Path.GetDirectoryName(path) && commands.Single(c => c.Id == "files.agent").Target == result.Here,
            "a result uses its real parent folder");
        foreach (var id in new[] { "files.edit", "files.rename" })
        {
            var command = commands.Single(c => c.Id == id);
            Check(command.UnavailableReason is not null, "recursive results are read only");
            await command.Execute();
        }
        Check(!called && commands.Single(c => c.Id == "files.preview").UnavailableReason is null,
            "read-only files can still be previewed");
        var marked = FileCommands.For(result with { Recursive = false }, availability, _ => Task.CompletedTask,
            () => true, canRename: false);
        Check(marked.Single(c => c.Id == "files.rename").UnavailableReason is not null, "no rename with marks");
    }

    private static void CheckGitBadges()
    {
        var root = Path.GetFullPath("workspace");
        var folder = Path.Combine(root, "app");
        var status = new ReviewStatus(root, "main",
            [new(" M", "app/main.cs"), new("??", "app/doc/start.md"), new("UU", "app/config"),
             new("D ", "app-old/outside.cs")], 0, false, true);
        var badges = FileGit.Badges(status, folder);
        Check(badges.Count == 4 && badges[Path.Combine(folder, "main.cs")] == "M" &&
            badges[Path.Combine(folder, "doc", "start.md")] == "?" &&
            badges[Path.Combine(folder, "doc")] == "…" && badges[Path.Combine(folder, "config")] == "!",
            "Git status identifies changes and subfolders within the panel only");
    }

    private static void CheckDrafts()
    {
        const string solution = @"D:\Projects\With spaces\My.sln";
        Check(FileDraft.Dotnet(solution, true) == $"dotnet test \"{solution}\"" &&
            FileDraft.Dotnet(solution, false) == $"dotnet build \"{solution}\"", "quoted command without Enter");
        foreach (var input in new[] { "not-a-project.txt", "a%X%.csproj", "$(run).sln", "quote\"here.fsproj",
                     "line\nbreak.vbproj", "tick\text.slnx", "let`s.sln", "hello!name!.csproj", "x”y.sln" })
            Check(FileDraft.Dotnet(input, false) is null, "ignore shell expansions and unsafe project names");

        var changes = new ReviewStatus("private-root", "main",
            [new("??", "new.txt"), new("R ", "current", "previous")], 5, false, false);
        var summary = FileGit.Changes(changes);
        Check(summary.Contains("new.txt") && summary.Contains("previous → current") && summary.Contains(changes.Missing!) &&
            !summary.Contains(changes.Root), "changes report renames and omissions without the absolute path");

        var folder = Directory.CreateTempSubdirectory("al-file-drafts-").FullName;
        try
        {
            var file = Path.Combine(folder, "note.txt");
            var child = Directory.CreateDirectory(Path.Combine(folder, "child")).FullName;
            File.WriteAllText(Path.Combine(child, "private.txt"), "not selected");
            File.WriteAllText(file, "sample\n" + string.Concat(Enumerable.Repeat("😀", 2000)));
            var target = new FileContext(folder, null, true, new(file, false));
            var text = FileDraft.Explain(target);
            Check(text.StartsWith("Explain") && text.Contains("sample") && text.EndsWith("excerpt only") &&
                text.Length <= SharingPolicy.MaximumQuestion && !text.Contains(folder), "bounded file excerpt without parent path");
            _ = new System.Text.UTF8Encoding(false, true).GetBytes(text);
            var listing = FileDraft.Explain(target with { Row = null });
            Check(listing.Contains("note.txt") && listing.Contains("child/") &&
                !listing.Contains("sample") && !listing.Contains("private.txt"), "folder listing reads only direct entry names");
            var paths = FileDraft.Selection([file, child]);
            Check(paths.Contains(file) && paths.Contains(child) && !paths.Contains("sample"), "path handoff includes no file text");
            File.WriteAllBytes(file, [1, 0, 2]);
            try { FileDraft.Explain(target); throw new InvalidOperationException("Accepted binary file."); }
            catch (IOException) { }
            Directory.Delete(folder, true);
        }
        catch
        {
            Console.Error.WriteLine("File draft fixture retained at " + folder);
            throw;
        }
    }

    private static void Check(bool success, string label)
    {
        if (!success) throw new InvalidOperationException("Files command check failed for " + label);
    }
}
