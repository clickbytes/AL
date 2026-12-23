namespace AL.Desktop;

// A host can reconnect while the palette is open. Session IDs and profile choices
// are valid only for the generation that supplied them.
internal sealed class HostPalette(SessionController host)
{
    private readonly Guid generation = host.Generation;

    private bool Ready() => host.Connected && !host.Busy && host.Generation == generation;

    internal WorkspaceCommand Connect() => new("Connect", "", () =>
        !host.Connected && !host.Busy ? host.StartAsync() : Task.CompletedTask);

    internal IEnumerable<WorkspaceCommand> LaunchOptions(IEnumerable<WorkspaceCommand> options) =>
        options.Select(command => command.When(Ready));

    internal IEnumerable<WorkspaceCommand> Terminals(string? preferred, Func<Guid, Task> select,
        Func<string, Task> launch, Func<bool> canLaunch, IReadOnlyList<string> offered,
        Func<string, string> choiceName) =>
        SessionPalette.Terminals(host.Sessions,
            id => Ready() && host.Sessions.Any(s => s.Id == id) ? select(id) : Task.CompletedTask,
            offered, preferred,
            shell => canLaunch() && host.Generation == generation ? launch(shell) : Task.CompletedTask,
            WorkspaceStyle.ProfileLabel, choiceName);
}
