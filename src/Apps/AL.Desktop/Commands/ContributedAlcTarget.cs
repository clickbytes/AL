using AL.Commands;

namespace AL.Desktop;

// Sends contributed actions to the shared path and everything else to the built-in target.
internal sealed class ContributedAlcTarget(IAlcTarget builtIn, ContributedCommands commands, Guid? view,
    Func<string?> targetBlocker, Func<string, Task<CommandOutcome>>? builtInActions = null) : IAlcTarget
{
    /// <summary>How the last action ended, or null when none ran since <see cref="Forget"/>.</summary>
    internal CommandOutcome? Outcome { get; private set; }

    internal void Forget() => Outcome = null;

    public void Validate(Capability capability, AlcIntent intent)
    {
        if (intent != AlcIntent.Invoke || commands.Find(capability.Id) is not { } command)
        {
            builtIn.Validate(capability, intent);
            return;
        }
        if ((targetBlocker() ?? commands.Blocker(command, view)) is { } blocker)
            throw new InvalidOperationException(blocker);
    }

    public int ReadInteger(string id) => builtIn.ReadInteger(id);
    public void WriteInteger(string id, int value) => builtIn.WriteInteger(id, value);
    public ValueTask<int> ApplyIntegerAsync(string id, int? value, CancellationToken cancellation) =>
        builtIn.ApplyIntegerAsync(id, value, cancellation);
    public string ReadChoice(string id) => builtIn.ReadChoice(id);
    public void WriteChoice(string id, string value) => builtIn.WriteChoice(id, value);

    public async Task<string> InvokeAsync(string id, CancellationToken cancellation)
    {
        var command = commands.Find(id);
        if (command is null && builtInActions is null) return await builtIn.InvokeAsync(id, cancellation);
        cancellation.ThrowIfCancellationRequested();
        Outcome = command is null ? await builtInActions!(id) : await commands.RunAsync(command, view, targetBlocker);
        return Outcome.Message;
    }
}
