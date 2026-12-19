namespace AL.Desktop;

internal sealed record WorkspaceCommand(string Title, string Shortcut, Func<Task> Execute, string Aliases = "")
{
    internal WorkspaceCommand When(Func<bool> enabled) =>
        this with { Execute = () => enabled() ? Execute() : Task.CompletedTask };

    public bool Matches(string query) => query.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .All(word => Title.Contains(word, StringComparison.OrdinalIgnoreCase) ||
            Aliases.Contains(word, StringComparison.OrdinalIgnoreCase));
}

internal sealed class PaletteState
{
    private WorkspaceCommand[]? commands;
    private bool running;
    internal WorkspaceCommand[] Results { get; private set; } = [];

    internal bool Open(IEnumerable<WorkspaceCommand> items)
    {
        if (running) return false;
        commands = items.DistinctBy(command => command.Title, StringComparer.OrdinalIgnoreCase).ToArray();
        return true;
    }

    internal bool Filter(string? input)
    {
        if (commands is null) return false;
        var query = input?.Trim() ?? "";
        Results = commands.Where(command => command.Matches(query))
            .OrderByDescending(command => command.Title.StartsWith(query, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        return true;
    }

    internal void Close()
    {
        commands = null;
        Results = [];
    }

    internal async Task ExecuteAsync(WorkspaceCommand command, Action dismiss)
    {
        if (running || !Results.Any(row => ReferenceEquals(row, command))) return;
        running = true;
        try
        {
            dismiss();
            await command.Execute();
        }
        finally { running = false; }
    }
}
