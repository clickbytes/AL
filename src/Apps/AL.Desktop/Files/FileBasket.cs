namespace AL.Desktop;

internal sealed class FileBasket(WorkspaceContext workspace, FileBrowser browser, FileLocations locations,
    INotices notices, IToolPicker picker, IDialogs dialogs, BusyIndicator activity,
    Func<string?> localFolder, Func<Handoff, Task> send)
{
    private readonly Dictionary<Guid, FileCollection> fileCollections = [];
    internal FileCollection Collection
    {
        get
        {
            if (!fileCollections.TryGetValue(workspace.Id, out var value)) fileCollections[workspace.Id] = value = new();
            return value;
        }
    }

    internal Task AddToBasketAsync(string[] paths)
    {
        if (!browser.Enabled) return Task.CompletedTask;
        if (paths.Length == 0) { notices.Refuse("Mark files or select a file."); return Task.CompletedTask; }
        var added = Collection.Add(paths);
        var available = browser.CaptureAccess();
        notices.Post($"Added {added} · {Collection.Basket.Count} files in the basket", NoticeSeverity.Success,
            new NoticeAction("File basket", () => available() ? ShowBasketAsync() : Task.CompletedTask));
        return Task.CompletedTask;
    }

    internal Task ShowBasketAsync()
    {
        if (!browser.Enabled) return Task.CompletedTask;
        var current = browser.Capture();
        var collection = Collection;
        var items = collection.Basket.ToArray();
        if (items.Length == 0)
        {
            notices.Post("In Files, mark files and choose Add to file basket.", NoticeSeverity.Information);
            return Task.CompletedTask;
        }
        var options = new List<ToolChoice>
        {
            new("Copy all to folder…", "Existing files are skipped.", () => CopyBasketAsync(items, current)),
            new("Send paths to…", "Insert paths using the destination shell's quoting rules.", () =>
            {
                foreach (var path in items) LocalFiles.CheckFile(path);
                return send(Handoff.Files(items) with { StillAllowed = browser.CaptureAccess() });
            }),
            new("Clear basket", "Keep all files on disk.", () => { collection.Clear(); return Task.CompletedTask; })
        };
        foreach (var file in items)
            options.Add(new(Path.GetFileName(file), file, () => picker.ShowAsync(Path.GetFileName(file),
            [
                new("Quick Look", file, () => QuickLook.ShowAsync(dialogs, file, current)),
                new("Remove from basket", file, () => { collection.Remove(file); return ShowBasketAsync(); })
            ], current)));
        return picker.ShowAsync($"File basket · {items.Length}", options, current);
    }

    private async Task CopyBasketAsync(string[] items, Func<bool> current)
    {
        var folder = await dialogs.PickFolderAsync("Copy file basket to");
        if (folder is null || !current()) return;
        var transfer = new FileTransfer(items, folder, false) { AllowFolders = false };
        try
        {
            using var busy = activity.Begin("Checking destination…");
            transfer = await Task.Run(transfer.Review);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            if (current()) notices.Post(failure.Message, NoticeSeverity.Information);
            return;
        }
        if (!current() || !await dialogs.ConfirmAsync("Copy file basket", transfer.Question,
                "Copy", ConfirmationKind.Neutral) || !current()) return;
        var result = await browser.View.Copies.RunAsync(transfer, browser.Showing ? browser.View.Activity : activity,
            "Copying files…");
        notices.Post(result, NoticeSeverity.Information);
        if (current() && browser.Showing) await browser.View.ReloadAsync();
    }

    internal Task RecentFoldersAsync()
    {
        if (!browser.Enabled) return Task.CompletedTask;
        var folders = Collection.Folders.AsEnumerable();
        if (localFolder() is { } folder)
            folders = folders.Prepend(folder);
        var choices = folders.Distinct(StringComparer.OrdinalIgnoreCase).Select(path => new ToolChoice(path,
            "Open in Files", async () =>
            {
                LocalFiles.CheckFolder(path);
                if (browser.Showing) await browser.View.OpenFolderAsync(path);
                else locations.RevealLocation(new(path), true);
            })).ToArray();
        if (choices.Length != 0) return picker.ShowAsync("Recent folders", choices, browser.Capture());
        notices.Post("Browse folders in Files to build a recent list.", NoticeSeverity.Information);
        return Task.CompletedTask;
    }
}
