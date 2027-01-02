namespace AL.Desktop;

/// <summary>Session-local, explicit collections. A note or a folder from shell output is never a transfer source.</summary>
internal sealed class FileCollection
{
    private readonly List<string> basket = [];
    private readonly List<string> folders = [];
    private readonly List<string> favorites = [];
    internal IReadOnlyList<string> Favorites => favorites;

    internal void ToggleFavorite(string path)
    {
        if (favorites.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase)) != 0) return;
        LocalFiles.CheckFolder(path);
        if (favorites.Count >= 64) throw new IOException("Remove a favorite first. The session holds up to 64.");
        favorites.Insert(0, path);
    }
    internal IReadOnlyList<string> Basket => basket;
    internal IReadOnlyList<string> Folders => folders;

    internal void Remember(string folder)
    {
        folders.RemoveAll(p => string.Equals(p, folder, StringComparison.OrdinalIgnoreCase));
        folders.Insert(0, folder);
        if (folders.Count > 30) folders.RemoveAt(30);
    }

    internal int Add(IEnumerable<string> paths)
    {
        var before = basket.Count;
        var added = paths.Except(basket, StringComparer.OrdinalIgnoreCase).ToArray();
        if (before + added.Length > 256) throw new IOException("The file basket holds up to 256 files.");
        foreach (var path in added) LocalFiles.CheckFile(path);
        basket.AddRange(added);
        return basket.Count - before;
    }

    internal void Remove(string path) => basket.Remove(path);
    internal void Clear() => basket.Clear();
}
