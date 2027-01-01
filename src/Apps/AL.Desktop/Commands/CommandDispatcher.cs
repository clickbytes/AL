namespace AL.Desktop;

internal sealed class CommandDispatcher(
    CommandRegistry registry, Func<CommandContext> context, CommandScope scope, INotices notices)
{
    internal IEnumerable<WorkspaceCommand> Commands() => registry.Commands(context());

    internal async Task<bool> TryRunAsync(string id, string? variant)
    {
        if (!scope.Available || registry.Find(context(), id, variant) is not { } command) return false;
        if (command.UnavailableReason is { } reason) notices.Refuse(reason);
        else await command.Execute();
        return true;
    }

    internal string? ListedRefusal(string capability) => WorkspaceActionIds.CommandOf(capability) is { } id
        ? registry.Find(context(), id)?.UnavailableReason : null;
}
