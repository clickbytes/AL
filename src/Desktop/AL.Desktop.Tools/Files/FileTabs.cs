namespace AL.Desktop;

/// <summary>Only the selected tab owns live controls. Others remember their cursor, search and navigation.</summary>
internal sealed class FileTabs
{
    internal const int Limit = 8;
    private sealed class Tab
    {
        internal FileHistory History { get; } = new();
        internal FileVisit? Saved { get; set; }
    }

    private readonly List<Tab> tabs = [new()];
    private (int Index, string Folder, bool Close)? pending;

    internal int Active { get; private set; }
    internal int Count => tabs.Count;
    internal FileHistory History => tabs[Active].History;

    internal IEnumerable<string> Titles(string current)
    {
        for (var index = 0; index < tabs.Count; index++)
        {
            var folder = tabs[index].Saved?.Folder ?? current;
            var name = Path.GetFileName(folder);
            yield return $"{index + 1}  {(name.Length == 0 ? folder : name)}";
        }
    }

    // A null index opens a clean tab in the current folder. Closing first checks the adjacent folder.
    internal string? Request(string current, int? index = null, bool close = false)
    {
        if (pending.HasValue) return null;
        if (close)
        {
            if (Count < 2) return null;
            index = Active > 0 ? Active - 1 : 1;
        }
        if (index is null ? Count == Limit : index == Active || index.Value < 0 || index.Value >= Count) return null;
        var folder = index is { } target ? tabs[target].Saved!.Folder : current;
        pending = (index ?? Count, folder, close);
        return folder;
    }

    internal void Cancel()
    {
        pending = null;
        History.Cancel();
    }

    internal FileVisit? Arrive(string folder, FileVisit? previous)
    {
        var request = pending;
        pending = null;
        if (request is not { } target || previous is null || !FileHistory.Same(folder, target.Folder)) return null;
        var old = tabs[Active];
        old.History.Cancel();
        old.Saved = previous;
        if (target.Index == Count) tabs.Add(new Tab());
        var next = tabs[target.Index];
        if (target.Close) tabs.Remove(old);
        Active = tabs.IndexOf(next);
        var visit = next.Saved;
        next.Saved = null;
        return visit ?? previous with { Query = null, Matches = [], Status = "", Before = null, Marks = [] };
    }

    // A handoff between the dock and Files changes only the visible page, never a sibling tab.
    internal void Adopt(string folder, FileVisit? previous)
    {
        Cancel();
        string? cursor = null;
        History.Arrive(folder, previous, ref cursor);
    }
}
