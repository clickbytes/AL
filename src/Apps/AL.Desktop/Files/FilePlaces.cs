namespace AL.Desktop;

internal sealed record FileTerminalPlace(string Label, Func<string?> Folder);

/// <summary>Location choices belong to this window. Favorites have the same lifetime as the session basket.</summary>
internal sealed class FilePlaces(IToolPicker picker, Func<FileCollection> collection,
    Func<IEnumerable<(string Name, string Path)>> projects, Func<IEnumerable<FileTerminalPlace>> terminals)
{
    internal Task ViewAsync(Action<int> apply, Func<bool> current)
    {
        ToolChoice Choice(int mode, string title, string hint) =>
            new(title, $"Ctrl+{mode} · {hint}", () => { apply(mode); return Task.CompletedTask; });
        return picker.ShowAsync("Files · View",
        [
            Choice(1, "Compact", "Names and sizes"),
            Choice(2, "Details", "Names, sizes and modification dates"),
            Choice(3, "Preview in other panel", "Follow the cursor without changing folders"),
            Choice(4, "Folder tree", "Expand directories on demand")
        ], current);
    }

    internal async Task PickAsync(FilePanel panel, bool left, Func<bool> current,
        Func<string, Task> navigate, Action<FileTerminalPlace?> follow, Func<Task> browse)
    {
        var choices = new List<ToolChoice>();
        var store = collection();
        if (panel.Folder is { } folder)
        {
            var favorite = store.Favorites.Contains(folder, StringComparer.OrdinalIgnoreCase);
            choices.Add(new(favorite ? "Remove current favorite" : "Add current folder to favorites", folder, () =>
            {
                store.ToggleFavorite(folder);
                return Task.CompletedTask;
            }));
        }
        void Add(string group, string title, string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            choices.Add(new(group + " · " + title, path, () => navigate(path)));
        }
        foreach (var path in store.Favorites) Add("Favorite", path, path);
        Add("Places", "Home", LocalFiles.Home);
        Add("Places", "Desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
        Add("Places", "Documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
        Add("Places", "Downloads", Path.Combine(LocalFiles.Home, "Downloads"));
        choices.Add(new("Choose folder…", "Browse local folders", browse));
        foreach (var project in projects()) Add("Project", project.Name, project.Path);
        choices.Add(new("Stop following", "Keep this folder when terminals change", () =>
        {
            follow(null);
            return Task.CompletedTask;
        }));
        foreach (var place in terminals())
        {
            var path = place.Folder();
            if (path is null) continue;
            Add("Terminal", place.Label, path);
            choices.Add(new("Follow · " + place.Label, path, async () =>
            {
                if (place.Folder() is not { } latest) return;
                await navigate(latest);
                if (current() && string.Equals(panel.Folder, latest, StringComparison.OrdinalIgnoreCase)) follow(place);
            }));
        }
        foreach (var path in store.Folders) Add("Recent", path, path);
        var drives = await Task.Run(Drives);
        if (!current()) return;
        foreach (var drive in drives) Add("Drive", drive.Title, drive.Path);
        await picker.ShowAsync(left ? "Left · Locations" : "Right · Locations", choices, current, "Filter folders, projects or terminals…");
    }

    private static List<(string Title, string Path)> Drives()
    {
        var result = new List<(string, string)>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.DriveType == DriveType.Fixed && drive.IsReady)
                    result.Add(($"{drive.Name}   {drive.AvailableFreeSpace / 1073741824d:N1} GiB free", drive.Name));
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) { }
        }
        return result;
    }
}
