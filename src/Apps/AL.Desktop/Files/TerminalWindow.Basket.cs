namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private readonly Dictionary<Guid, FileCollection> fileCollections = [];
    private FileCollection Collection
    {
        get
        {
            if (!fileCollections.TryGetValue(Workspace.Id, out var value)) fileCollections[Workspace.Id] = value = new();
            return value;
        }
    }

    private Task AddToBasketAsync(string[] paths)
    {
        if (paths.Length == 0) { Refuse("Mark files or select a file."); return Task.CompletedTask; }
        var added = Collection.Add(paths);
        Notify($"Added {added} · {Collection.Basket.Count} files in the basket", NoticeSeverity.Success,
            new NoticeAction("File basket", ShowBasketAsync));
        return Task.CompletedTask;
    }

    private Task ShowBasketAsync()
    {
        var current = CaptureLocationTarget();
        var collection = Collection;
        var items = collection.Basket.ToArray();
        if (items.Length == 0)
        {
            Notify("In Files, mark files and choose Add to file basket.", NoticeSeverity.Information);
            return Task.CompletedTask;
        }
        var options = new List<ToolChoice>
        {
            new("Copy all to folder…", "Existing files are skipped.", () => CopyBasketAsync(items, current)),
            new("Send paths to…", "Insert paths using the destination shell's quoting rules.", () =>
            {
                foreach (var path in items) LocalFiles.CheckFile(path);
                return SendToAsync(Handoff.Files(items));
            }),
            new("Clear basket", "Keep all files on disk.", () => { collection.Clear(); return Task.CompletedTask; })
        };
        foreach (var file in items)
            options.Add(new(Path.GetFileName(file), file, () => ToolPicker.ShowAsync(this, Path.GetFileName(file),
            [
                new("Quick Look", file, () => QuickLook.ShowAsync(this, file, current)),
                new("Remove from basket", file, () => { collection.Remove(file); return ShowBasketAsync(); })
            ], current)));
        return ToolPicker.ShowAsync(this, $"File basket · {items.Length}", options, current);
    }

    private async Task CopyBasketAsync(string[] items, Func<bool> current)
    {
        var folder = await CliDialogs.PickFolderAsync("Copy file basket to");
        if (folder is null || !current()) return;
        var transfer = new FileTransfer(items, folder, false);
        if (!await ConfirmAsync("Copy file basket", $"Copy {items.Length} files to {folder}?\n\nExisting files will be skipped.",
                "Copy", ConfirmationKind.Neutral) || !current()) return;
        string result;
        using (var activity = (ShowingFiles ? files.Activity : statusBar.Activity).Begin("Copying files…", items.Length))
            result = await Task.Run(() => transfer.Run(activity.Report, activity.ShowItem));
        if (!current()) return;
        Notify(result, NoticeSeverity.Information);
        if (ShowingFiles) await files.ReloadAsync();
    }

    private Task RecentFoldersAsync()
    {
        var folders = Collection.Folders.AsEnumerable();
        if (RemoteLocationBlocker(ActiveController) is null && (ActivePane?.Footer ?? primaryFooter).LastFolder is { } folder)
            folders = folders.Prepend(folder);
        var choices = folders.Distinct(StringComparer.OrdinalIgnoreCase).Select(path => new ToolChoice(path,
            "Open in Files", async () =>
            {
                LocalFiles.CheckFolder(path);
                if (ShowingFiles) await files.OpenFolderAsync(path);
                else RevealLocation(new(path), true);
            })).ToArray();
        if (choices.Length != 0) return ToolPicker.ShowAsync(this, "Recent folders", choices, CaptureLocationTarget());
        Notify("Browse folders in Files to build a recent list.", NoticeSeverity.Information);
        return Task.CompletedTask;
    }
}
