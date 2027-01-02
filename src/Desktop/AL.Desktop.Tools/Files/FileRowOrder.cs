namespace AL.Desktop;

internal sealed record FileRowOrder(FileOrder Order, bool Descending) : IComparer<FileEntry>
{
    public int Compare(FileEntry? a, FileEntry? b)
    {
        if (a is null || b is null) return a is null ? b is null ? 0 : -1 : 1;
        if (a.IsParent != b.IsParent) return a.IsParent ? -1 : 1;
        if (a.IsFolder != b.IsFolder) return a.IsFolder ? -1 : 1;
        var names = StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
        var value = Order switch
        {
            FileOrder.Size => a.Size.CompareTo(b.Size),
            FileOrder.Modified => a.ModifiedUtc.CompareTo(b.ModifiedUtc),
            _ => names
        };
        if (value != 0) return Descending ? -value : value;
        return names != 0 ? names : StringComparer.Ordinal.Compare(a.Path, b.Path);
    }

    internal int Index(IReadOnlyList<FileEntry> entries, FileEntry item)
    {
        var low = 0;
        var high = entries.Count;
        while (low < high)
        {
            var middle = low + (high - low) / 2;
            if (Compare(entries[middle], item) <= 0) low = middle + 1;
            else high = middle;
        }
        return low;
    }
}
