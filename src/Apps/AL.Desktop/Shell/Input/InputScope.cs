namespace AL.Desktop;

/// <summary>A surface that holds the keys, and what that means for the terminal behind it.</summary>
/// <param name="Name">Which surface. Its place in the order below says which of several speaks.</param>
/// <param name="Destination">Where the status bar says the keys go. Null leaves that to the terminal.</param>
/// <param name="DropRefusal">Why files cannot be dropped. Null while the terminal still takes input.</param>
internal sealed record InputScope(string Name, string? Destination, string? DropRefusal)
{
    private static readonly string[] Order =
        ["Find", "Console", "Palette", "Quick Ask AL", "Explorer", "Right dock", "Tool page", "Dialog"];

    internal static InputScope Find { get; } = new("Find", "Keys go to Find", TerminalDrop.FindOpen);
    internal static InputScope CommandConsole { get; } =
        new("Console", $"Keys go to the {CommandsPanel.ConsoleName}", TerminalDrop.CommandsOpen);
    internal static InputScope Palette { get; } = new("Palette", "Keys go to Palette", TerminalDrop.PaletteOpen);
    internal static InputScope Dialog { get; } = new("Dialog", null, TerminalDrop.Busy);
    // The Explorer and the right dock take the keys while paste, voice and dropped files still reach the terminal.
    internal static InputScope Explorer { get; } = new("Explorer", "Keys go to Explorer", null);

    internal static InputScope RightDock(string page) =>
        new("Right dock", $"Right dock · {page} · Esc to terminal", null);

    internal static InputScope QuickAsk(string destination) => new("Quick Ask AL", destination, TerminalDrop.Busy);

    internal static InputScope ToolPage(string? page) => new("Tool page", page, TerminalDrop.Busy);

    /// <summary>Lower speaks first.</summary>
    internal int Rank => Array.IndexOf(Order, Name) is var rank and >= 0 ? rank
        : throw new InvalidOperationException($"{Name} has no place in the order of the input scopes.");
}
