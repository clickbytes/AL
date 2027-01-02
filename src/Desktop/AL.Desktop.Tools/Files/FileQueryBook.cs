namespace AL.Desktop;

/// <summary>Session-only queries. A search string may contain private content.</summary>
internal sealed class FileQueryBook
{
    private readonly List<FileQuery> recent = [], pins = [];
    internal IEnumerable<FileQuery> Queries => pins.Concat(recent);
    internal bool Pinned(FileQuery query) => pins.Contains(query);

    internal void Remember(FileQuery query)
    {
        if (string.IsNullOrWhiteSpace(query.Text) || Pinned(query)) return;
        recent.Remove(query);
        recent.Insert(0, query);
        if (recent.Count > 12) recent.RemoveAt(recent.Count - 1);
    }

    internal void Toggle(FileQuery query)
    {
        if (string.IsNullOrWhiteSpace(query.Text)) return;
        if (pins.Remove(query)) { Remember(query); return; }
        recent.Remove(query);
        pins.Insert(0, query);
        if (pins.Count > 8)
        {
            var last = pins[^1];
            pins.RemoveAt(pins.Count - 1);
            Remember(last);
        }
    }
}
