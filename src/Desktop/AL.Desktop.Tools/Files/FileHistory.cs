namespace AL.Desktop;

internal enum FileOrder { Name, Size, Modified }

internal sealed record FileVisit(string Folder, string? Cursor, string? Before, string[] Marks,
    FileQuery? Query, FileEntry[] Matches, string Status, FileOrder Order, bool Descending, bool Hidden, bool Details);

/// <summary>Commit a history step only once the destination directory has actually opened.</summary>
internal sealed class FileHistory
{
    private readonly List<FileVisit> back = [], forward = [];
    private (string Folder, int Step, string? Select)? request;
    internal FileVisit? Previous => back.LastOrDefault();
    internal FileVisit? Next => forward.LastOrDefault();

    internal void Request(string folder, int step = 0, string? select = null) => request = (folder, step, select);
    internal void Cancel() => request = null;

    internal FileVisit? Arrive(string folder, FileVisit? previous, ref string? select)
    {
        var pending = request;
        request = null;
        if (previous is null) return null;
        var step = 0;
        if (pending is { } ticket && Same(ticket.Folder, folder))
        {
            select ??= ticket.Select;
            step = ticket.Step;
        }
        if (step != 0)
        {
            var source = step < 0 ? back : forward;
            if (source.LastOrDefault() is { } next && Same(next.Folder, folder))
            {
                source.RemoveAt(source.Count - 1);
                Push(step < 0 ? forward : back, previous);
                return next;
            }
        }
        if (!Same(previous.Folder, folder) || previous.Query is not null && select is not null)
        {
            Push(back, previous);
            forward.Clear();
        }
        return null;
    }

    private static void Push(List<FileVisit> history, FileVisit visit)
    {
        if (history.Count >= 16) history.RemoveAt(0);
        history.Add(visit);
    }

    internal static bool Same(string? first, string? second) => string.Equals(first, second, StringComparison.OrdinalIgnoreCase);
}

internal sealed class FileMarks
{
    private readonly HashSet<string> paths = new(StringComparer.Ordinal);
    private readonly HashSet<string> folders = new(StringComparer.OrdinalIgnoreCase);
    internal int Count => paths.Count;
    internal long Bytes { get; private set; }
    internal bool HasFolders => folders.Count > 0;
    internal IReadOnlySet<string> Folders() => new HashSet<string>(folders, StringComparer.OrdinalIgnoreCase);
    internal bool Contains(FileEntry item) => paths.Contains(item.Path);
    internal void Set(FileEntry item, bool value)
    {
        if (item.IsParent) return;
        if (value)
        {
            if (paths.Add(item.Path)) Bytes += item.Size;
        }
        else if (paths.Remove(item.Path)) Bytes -= item.Size;
        if (!item.IsFolder) return;
        if (value) folders.Add(item.Path);
        else folders.Remove(item.Path);
    }
    internal void Restore(IEnumerable<string> selected, IReadOnlyList<FileEntry> entries)
    {
        paths.Clear();
        paths.UnionWith(selected);
        folders.Clear();
        Bytes = 0;
        if (paths.Count == 0) return;
        paths.IntersectWith(entries.Where(e => !e.IsParent).Select(e => e.Path));
        Bytes = entries.Where(Contains).Sum(item => item.Size);
        folders.UnionWith(entries.Where(e => e.IsFolder && Contains(e)).Select(e => e.Path));
    }
    internal string[] All() => [.. paths];
    internal int Hidden(IEnumerable<FileEntry> shown) => paths.Count == 0 ? 0 : paths.Count - shown.Count(Contains);
    internal string[] Selection(IEnumerable<FileEntry> entries, FileEntry? current, bool filesOnly)
    {
        if (paths.Count > 0) return [.. entries.Where(e => (!filesOnly || !e.IsFolder) && Contains(e)).Select(e => e.Path)];
        return current is { IsParent: false } row && !(filesOnly && row.IsFolder) ? [row.Path] : [];
    }
}
