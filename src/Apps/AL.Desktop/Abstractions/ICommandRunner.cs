namespace AL.Desktop;

/// <summary>Runs commands of the window by their IDs, as the palette and the shortcuts do.</summary>
internal interface ICommandRunner
{
    /// <summary>False while a dialog is open or the window closes.</summary>
    bool Available { get; }

    /// <summary>Runs the command, or says why it cannot run.</summary>
    Task RunAsync(string id, string? variant = null);
}
