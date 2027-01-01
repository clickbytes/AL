namespace AL.Desktop;

/// <summary>Commands that are listed together, in the order in which they are listed.</summary>
internal interface ICommandSource
{
    IEnumerable<WorkspaceCommand> Commands(CommandContext context);
}

/// <summary>Commands that another class makes, or one group of a source with several.</summary>
internal sealed class DelegatedCommands(string name, Func<CommandContext, IEnumerable<WorkspaceCommand>> commands)
    : ICommandSource
{
    public IEnumerable<WorkspaceCommand> Commands(CommandContext context) => commands(context);

    public override string ToString() => name;
}

internal static class CommandSteps
{
    /// <summary>An action with nothing to wait for, as a command runs it.</summary>
    internal static Func<Task> Immediate(Action action) => () =>
    {
        action();
        return Task.CompletedTask;
    };
}
