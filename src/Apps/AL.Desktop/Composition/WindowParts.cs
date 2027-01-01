namespace AL.Desktop;

/// <summary>
/// The parts of one window, built by hand. Each area builds its own. They exist before the window lays out its
/// surfaces, so a part can give the window a view.
/// </summary>
internal sealed class WindowParts : IAsyncDisposable
{
    private readonly PartOwner owner = new();

    internal WindowParts(WindowContext window)
    {
        Panes = new(window, owner);
        Terminals = new(window, owner);
        Sessions = new(window, owner);
        Tools = new(window, owner);
        Commands = new(window, owner);
    }

    internal PaneParts Panes { get; }
    internal TerminalParts Terminals { get; }
    internal SessionParts Sessions { get; }
    internal ToolParts Tools { get; }
    internal CommandParts Commands { get; }

    public ValueTask DisposeAsync() => owner.DisposeAsync();
}
