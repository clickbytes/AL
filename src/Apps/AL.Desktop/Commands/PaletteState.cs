namespace AL.Desktop;

internal enum PaletteCategory { App, Session, Screen, Pane, Terminal, Window, Project, Dev, Files }

internal sealed record WorkspaceCommand(string Title, string Shortcut, Func<Task> Execute, string Aliases = "",
    PaletteCategory Category = PaletteCategory.App, string Target = "", string? UnavailableReason = null,
    string? Id = null, Guid? TargetId = null, string? Variant = null, string[]? Secret = null,
    bool IdentityAlias = false, bool PerObject = false)
{
    // A command without an operation ID is identified by what the palette shows.
    internal (string Operation, Guid? Target, string? Variant) Identity =>
        ((Id ?? $"{Category}\u001f{Title}\u001f{Target}").ToUpperInvariant(), TargetId, Variant);

    // A command of the focused pane or screen stays the same command when the focus moves.
    internal (string, Guid?, string?) RecentKey =>
        ((Id ?? Title).ToUpperInvariant(), PerObject ? TargetId : null, Variant);

    /// <summary>The same command with this reason; without a reason it keeps its own.</summary>
    internal WorkspaceCommand Blocked(string? reason) =>
        reason is null ? this : this with { UnavailableReason = reason };

    /// <summary>Whether the window is still as it was when the command was listed.</summary>
    internal Func<bool> Current { get; init; } = static () => true;

    internal WorkspaceCommand When(Func<bool> enabled) => this with
    {
        Execute = () => enabled() ? Execute() : Task.CompletedTask,
        Current = () => enabled() && Current()
    };

    public bool Matches(string query) => Rank(query, query.Split(' ', StringSplitOptions.RemoveEmptyEntries)) >= 0;

    internal int Rank(string query, string[] words)
    {
        const StringComparison comparison = StringComparison.OrdinalIgnoreCase;
        // A secret command stays hidden for every query except one of its codes (see DevMode).
        if (Secret is not null) return DevMode.Matches(Secret, query) ? 0 : -1;
        if (words.Length == 0) return 0;
        if (Title.Equals(query, comparison)) return 0;
        if (Title.StartsWith(query, comparison)) return 1;
        var rank = 2;
        foreach (var word in words)
        {
            if (Title.StartsWith(word, comparison) || Title.Contains(" " + word, comparison)) continue;
            if (Aliases.Contains(word, comparison) || Category.ToString().Contains(word, comparison) ||
                Category == PaletteCategory.Pane && word.Equals("panel", comparison) ||
                Category == PaletteCategory.Screen && word.Equals("tab", comparison))
                rank = Math.Max(rank, 3);
            else if (Title.Contains(word, comparison)) rank = Math.Max(rank, 4);
            else if (Target.Contains(word, comparison)) rank = 5;
            else return -1;
        }
        return rank;
    }
}

internal sealed class PaletteState
{
    private WorkspaceCommand[]? commands;
    internal bool IsRunning { get; private set; }
    private readonly PaletteRecents recents = new();
    internal WorkspaceCommand[] Results { get; private set; } = [];
    /// <summary>For each result the heading above it, if it starts a group.</summary>
    internal string?[] Headings { get; private set; } = [];

    internal bool Open(IEnumerable<WorkspaceCommand> items)
    {
        if (IsRunning) return false;
        var candidates = items.ToArray();
        foreach (var group in candidates.GroupBy(command => command.Identity))
        {
            var distinct = group.Distinct<WorkspaceCommand>(ReferenceEqualityComparer.Instance).ToArray();
            if (distinct.Length > 1 && distinct.Skip(1).Any(command => !command.IdentityAlias))
                throw new InvalidOperationException($"Palette command identity collision: {group.Key.Operation}.");
        }
        commands = candidates.DistinctBy(command => command.Identity).ToArray();
        Results = [];
        Headings = [];
        return true;
    }

    internal bool Filter(string? input)
    {
        if (commands is null) return false;
        var query = input?.Trim() ?? "";
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var found = commands.Select(command => (Command: command, Rank: command.Rank(query, words)))
            .Where(item => item.Rank >= 0).ToArray();
        if (words.Length == 0)
            (Results, Headings) = PaletteOrder.Grouped(found.Select(item => item.Command).ToArray(), recents);
        else
        {
            Results = found.OrderBy(item => item.Command.UnavailableReason is not null)
                .ThenBy(item => item.Rank)
                .ThenByDescending(item => item.Command.Category == PaletteCategory.Files)
                .ThenBy(item => recents.Age(item.Command))
                .Select(item => item.Command).ToArray();
            Headings = new string?[Results.Length];
        }
        return true;
    }

    internal void Close()
    {
        commands = null;
        Results = [];
        Headings = [];
    }

    /// <param name="outdated">Tells the person that nothing ran, because the window changed after the command was listed.</param>
    internal async Task ExecuteAsync(WorkspaceCommand command, Action dismiss, Action? outdated = null)
    {
        if (IsRunning || command.UnavailableReason is not null ||
            !Results.Any(row => ReferenceEquals(row, command))) return;
        IsRunning = true;
        try
        {
            dismiss();
            if (!command.Current())
            {
                outdated?.Invoke();
                return;
            }
            recents.Record(command);
            await command.Execute();
        }
        finally { IsRunning = false; }
    }
}
