using AL.Commands;

namespace AL.Desktop;

// Permits is asked again immediately before every run, so a source can withdraw a permission.
internal sealed record CommandSource(Func<string, bool> Permits, Func<CommandContribution, Guid?, Task<string>> Run);

internal sealed record CommandOutcome(string Message, bool Refused = false);

// The one path by which the palette and AL Commands run a contributed command.
internal sealed class ContributedCommands(CommandCatalog catalog, Func<CommandContribution, Task<bool>> confirm)
{
    internal const string Changed = "This command changed or was removed. Reopen Commands to select it again.";
    internal const string Unavailable = "Commands are unavailable now.";
    private readonly Dictionary<string, CommandSource> sources = new(StringComparer.Ordinal);

    internal CommandContribution? Find(string id) => catalog.Find(id);

    internal void Publish(string source, IReadOnlyList<CommandContribution> commands, CommandSource handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        // Replace validates first: a refused update keeps the previous handler as well.
        catalog.Replace(source, commands);
        sources[source] = handler;
    }

    internal string? Blocker(CommandContribution prepared, Guid? view)
    {
        if (catalog.Find(prepared.Id) != prepared) return Changed;
        if (prepared.Scope == CapabilityScope.View && view is null) return "Select a terminal tab first.";
        return Source(prepared) is { } source && source.Permits(prepared.ExecutePermission)
            ? null : $"Permission {prepared.ExecutePermission} is not granted.";
    }

    internal async Task<CommandOutcome> RunAsync(CommandContribution prepared, Guid? view, Func<string?> targetBlocker)
    {
        string? Refusal() => targetBlocker() ?? Blocker(prepared, view);

        if (Refusal() is { } refusal) return new(refusal, true);
        if (prepared.RequiresConfirmation)
        {
            if (!await confirm(prepared)) return new($"Cancelled: {prepared.Title}");
            if (Refusal() is { } late) return new(late, true);
        }
        return new(await Source(prepared)!.Run(prepared, view));
    }

    internal IEnumerable<WorkspaceCommand> Palette(Guid? view, Func<string?> targetBlocker,
        Action<CommandOutcome> report) => catalog.Contributions.Select(command => new WorkspaceCommand(
            command.Title, "", async () =>
            {
                try { report(await RunAsync(command, view, targetBlocker)); }
                catch (Exception failure) { report(new(failure.Message, true)); }
            },
            command.Id, PaletteCategory.Session, UnavailableReason: Blocker(command, view),
            // The prefix keeps contributions apart from the palette's own operation IDs.
            Id: "contributed:" + command.Id)).ToArray();

    private CommandSource? Source(CommandContribution command) =>
        catalog.SourceOf(command.Id) is { } name ? sources.GetValueOrDefault(name) : null;
}
