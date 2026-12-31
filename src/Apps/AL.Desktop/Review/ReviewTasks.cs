namespace AL.Desktop;

internal sealed record ReviewItem(string Title, string Body);

/// <summary>Keep snapshots separate from mutable terminal output and later Git refreshes.</summary>
internal sealed class ReviewTask(string name)
{
    internal const int MaxCharacters = 64 * 1024;
    internal const int MaxItems = 40;
    private readonly List<ReviewItem> items = [];
    internal string Name { get; } = name;
    internal string? Folder { get; private set; }
    internal IReadOnlyList<ReviewItem> Items => items;
    internal IReadOnlyList<ReviewItem> Problems { get; set; } = [];
    public override string ToString() => Name;

    internal void Connect(string root)
    {
        if (Folder is not null && !string.Equals(Folder, root, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Create another task for a different folder.");
        Folder = root;
    }

    internal string Add(ReviewItem item)
    {
        if (string.IsNullOrWhiteSpace(item.Body)) return "Select some text first.";
        if (items.Contains(item)) return "This item is already in context.";
        if (items.Count >= MaxItems || Format().Length + item.Title.Length + item.Body.Length + 8 > MaxCharacters)
            return "Context is full. Select a smaller excerpt or remove an item.";
        items.Add(item);
        return "Added to context.";
    }

    internal void Remove(ReviewItem item) => items.Remove(item);

    internal string Format() => "Task · " + Name + string.Concat(items.Select(x => $"\n\n[{x.Title}]\n{x.Body}"));
}

internal sealed class ReviewTasks
{
    private readonly List<ReviewTask> tasks = [new("Current task")];
    internal IReadOnlyList<ReviewTask> All => tasks;
    internal ReviewTask Current { get; private set; }

    internal ReviewTasks() => Current = tasks[0];

    internal void Choose(ReviewTask task)
    {
        if (tasks.Contains(task)) Current = task;
    }

    internal bool Create(string name)
    {
        name = name.Trim();
        if (name.Length is 0 or > 100 || name.Any(char.IsControl) ||
            tasks.Any(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) return false;
        tasks.Add(Current = new(name));
        return true;
    }
}
