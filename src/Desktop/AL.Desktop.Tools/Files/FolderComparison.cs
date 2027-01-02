namespace AL.Desktop;

/// <summary>A read-only comparison by relative name, type, size and modification time.</summary>
internal sealed record FolderComparison(int Same, FolderComparison.Change[] Changes)
{
    internal sealed record Change(string Name, string Reason, LocalTree.Item? Left, LocalTree.Item? Right)
    {
        public override string ToString() => $"{Reason}  ·  {Name}";
    }

    internal static FolderComparison Read(string left, string right, CancellationToken stop)
    {
        var before = LocalTree.Read(left, stop);
        var after = LocalTree.Read(right, stop).Items.ToDictionary(item => item.Relative,
            StringComparer.OrdinalIgnoreCase);
        var changes = new List<Change>();
        var same = 0;
        foreach (var item in before.Items)
        {
            stop.ThrowIfCancellationRequested();
            after.Remove(item.Relative, out var other);
            var reason = other is null ? "Only left"
                : item.Folder != other.Folder ? "File vs folder"
                : item.Size != other.Size ? "Different size"
                : !item.Folder && item.ModifiedUtc != other.ModifiedUtc ? "Different time"
                : null;
            if (reason is null) same++;
            else changes.Add(new(item.Relative, reason, item, other));
        }
        foreach (var item in after.Values)
        {
            stop.ThrowIfCancellationRequested();
            changes.Add(new(item.Relative, "Only right", null, item));
        }
        return new(same, changes.OrderBy(change => change.Name, StringComparer.OrdinalIgnoreCase).ToArray());
    }
}
