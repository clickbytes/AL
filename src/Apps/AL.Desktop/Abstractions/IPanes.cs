namespace AL.Desktop;

/// <summary>The screens and panes of a window, to read. Code that opens, moves or removes panes changes them.</summary>
internal interface IPanes
{
    /// <summary>The panes of each screen and how they share its room.</summary>
    IReadOnlyDictionary<Guid, WorkspaceLayout> Layouts { get; }

    /// <summary>The panes of all screens by their IDs.</summary>
    IReadOnlyDictionary<Guid, Pane> Views { get; }

    /// <summary>The screen that the person works in, or null on Home.</summary>
    Guid? DisplayedScreen { get; }

    WorkspaceLayout? ActiveLayout { get; }
    Pane? ActivePane { get; }
}
