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

        Check(actions.Length == 9 && actions.All(c => c.Category == PaletteCategory.Files), "file commands");
        Check(actions.Single(c => c.Id == "files.terminal").Target == "left" &&
            actions.Single(c => c.Id == "files.copypath").Target == entry.Path, "folder and file targets");
        var child = context with { Row = new FileEntry("left/child", true) };
        Check(child.Here == "left/child" && child.PathToCopy == child.Here, "selected folder");
        var parent = context with { OnLeft = false, Row = new FileEntry("parent", true, IsParent: true) };
        Check(parent.Here == "right" && parent.PathToCopy == "right", "parent row keeps active folder");
        var single = FileCommands.For(child with { Right = null }, availability, _ => Task.CompletedTask, () => true).ToArray();
        Check(single.Length == 7 && single.Single(c => c.Id == "files.both").UnavailableReason is not null,
            "no preview of a folder or paired launch with a missing panel");

        var palette = new PaletteState();
        var global = new WorkspaceCommand("Copy path", "", () => Task.CompletedTask);
        palette.Open([global]);
        palette.Filter("");
        await palette.ExecuteAsync(global, palette.Close);
        palette.Open([global, .. actions]);
        palette.Filter("");
        Check(palette.Headings[0] == "Files" && palette.Headings[actions.Length] == "Recent", "context before recents");
        await palette.ExecuteAsync(actions.Single(c => c.Id == "files.agent"), palette.Close);
        Check(ran is null, "disabled agent");
        palette.Filter("copy path");
        Check(palette.Results.First().Id == "files.copypath", "context wins an equal search rank");
        await palette.ExecuteAsync(palette.Results.First(), palette.Close);
        Check(ran == FileAction.CopyPath, "context dispatch");
        palette.Open([global, .. actions]);
        palette.Filter("");
        Check(palette.Results.Length == actions.Length + 1 && palette.Headings[actions.Length] == "Recent",
            "recent context command appears only in Files");
        var refused = false;
        focused = child;
        await palette.ExecuteAsync(actions[0], palette.Close, () => refused = true);
        Check(refused && ran == FileAction.CopyPath, "changed cursor invalidates a listed command");
        Console.WriteLine("PASS Files targets, availability, palette order and stale cursor");
    }

    private static void Check(bool success, string label)
    {
        if (!success) throw new InvalidOperationException("Files command check failed for " + label);
    }
}
