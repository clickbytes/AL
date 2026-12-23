namespace AL.Commands;

// The fixed registry plus the current contributions. Not thread safe: use it from one thread.
public sealed class CommandCatalog
{
    private readonly CapabilityRegistry fixedRegistry;
    private (string Source, CommandContribution Command)[] current = [];

    public CommandCatalog(CapabilityRegistry fixedRegistry)
    {
        ArgumentNullException.ThrowIfNull(fixedRegistry);
        this.fixedRegistry = Registry = fixedRegistry;
    }

    public CapabilityRegistry Registry { get; private set; }
    public IReadOnlyList<CommandContribution> Contributions { get; private set; } = [];
    public event Action? Changed;

    public CommandContribution? Find(string id) => current.FirstOrDefault(entry => entry.Command.Id == id).Command;

    public string? SourceOf(string id) => current.FirstOrDefault(entry => entry.Command.Id == id).Source;

    // Replaces everything one source contributed. A refused update leaves the previous snapshot.
    public void Replace(string source, IReadOnlyList<CommandContribution> contributions)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        ArgumentNullException.ThrowIfNull(contributions);
        var next = current.Where(entry => entry.Source != source).ToList();
        // The palette compares identities without case, so two IDs may not differ only in case.
        var ids = new HashSet<string>(fixedRegistry.Entries.Select(entry => entry.Id)
            .Concat(next.Select(entry => entry.Command.Id)), StringComparer.OrdinalIgnoreCase);
        foreach (var command in contributions)
        {
            Require(command);
            if (!ids.Add(command.Id))
                throw new ArgumentException($"Command ID is already in use: {command.Id}.", nameof(contributions));
            next.Add((source, command));
        }

        var snapshot = next.ToArray();
        var commands = Array.AsReadOnly(snapshot.Select(entry => entry.Command).ToArray());
        Registry = commands.Count == 0 ? fixedRegistry : fixedRegistry.Extend(commands.Select(command =>
            new Capability(command.Id, CapabilityKind.Action, command.Scope)
                { ExecutePermission = command.ExecutePermission }));
        current = snapshot;
        Contributions = commands;
        Changed?.Invoke();
    }

    private static void Require(CommandContribution command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.Id is null || !AlcParser.IsIdentifier(command.Id))
            throw new ArgumentException($"Command ID cannot be read by AL Commands: {command.Id}.", nameof(command));
        if (string.IsNullOrWhiteSpace(command.Title))
            throw new ArgumentException($"Command title is blank: {command.Id}.", nameof(command));
        if (string.IsNullOrWhiteSpace(command.ExecutePermission) || !Enum.IsDefined(command.Scope))
            throw new ArgumentException($"Command permission or scope is missing: {command.Id}.", nameof(command));
    }
}
