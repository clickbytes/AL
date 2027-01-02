namespace AL.Desktop;

/// <summary>
/// Every command of a window has one definition, in one of these sources. The palette lists them all; a shortcut, a
/// button, a menu and the AL console find the one they run by its ID.
/// </summary>
/// <param name="sources">In the order in which the palette lists them.</param>
/// <param name="developer">Listed last, and without the shortcuts of the panes.</param>
/// <param name="available">Whether the window can run a command now.</param>
/// <param name="withShortcut">Names the shortcut that the person chose for a command.</param>
internal sealed class CommandRegistry(IReadOnlyList<ICommandSource> sources, ICommandSource developer,
    Func<bool> available, Func<WorkspaceCommand, WorkspaceCommand> withShortcut,
    FeatureLifetime? features = null)
{

    internal IEnumerable<WorkspaceCommand> Commands(CommandContext context)
    {
        foreach (var source in sources)
            foreach (var command in source.Commands(context))
            {
                if (features is null || CommandFeatures.Required(command.Id, command.Variant) is not { } feature)
                    yield return withShortcut(command).When(available);
                else
                {
                    var current = features.Capture(feature);
                    if (current()) yield return withShortcut(command).When(() => available() && current());
                }
            }
        foreach (var command in developer.Commands(context))
            yield return command.When(available);
    }

    /// <summary>The command with this ID and variant. Commands after it are not made.</summary>
    internal WorkspaceCommand? Find(CommandContext context, string id, string? variant = null) =>
        Commands(context).FirstOrDefault(command => command.Id == id && command.Variant == variant);

    /// <summary>
    /// One line for each command that is listed twice, with the sources that list it. The palette cannot open with one.
    /// </summary>
    internal string[] Collisions(CommandContext context) => sources.Append(developer)
        .SelectMany(source => source.Commands(context).Select(command => (Command: command, Source: source)))
        .GroupBy(listed => listed.Command.Identity)
        .Where(same => same.Skip(1).Any(listed => !listed.Command.IdentityAlias))
        .Select(same => $"{same.Key.Operation}: {string.Join(", ", same.Select(listed => listed.Source.ToString()))}")
        .ToArray();
}
