using System.Reflection;
using System.Text.RegularExpressions;
using AL.Desktop;

/// <summary>
/// The commands of the palette in one state, in the order of the window, as a table that compares line by line. A
/// change of how commands are made leaves it as it is.
/// </summary>
internal static partial class TourCommands
{
    private const string Header = "id\ttitle\tcategory\ttarget\tshortcut\tvariant\taliases\trecent\tunavailable";

    /// <summary>Writes the table of the state, and fails when the window lists no command.</summary>
    internal static void Write(TourState state, TourComputer computer, string file)
    {
        using var scene = TourScene.Open(state, computer);
        // Projects, accounts and shells are read after the window opens.
        TourCapture.Settle(scene.Surface, () => scene.Loading, computer.Hide);
        var commands = (IEnumerable<WorkspaceCommand>)typeof(TerminalWindow)
            .GetMethod("Commands", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(scene.Window, null)!;
        var rows = commands.Select(command => Row(computer, command.Id, command.Title, command.Category.ToString(),
            command.Target, command.Shortcut, command.Variant, command.Aliases,
            command.PerObject ? "per object" : "", command.UnavailableReason)).ToArray();
        if (rows.Length == 0) throw new InvalidOperationException("The window lists no command.");
        File.WriteAllText(file, string.Join('\n', rows.Prepend(Header)) + "\n");
    }

    // The data folder and identifiers differ from run to run.
    private static string Row(TourComputer computer, params string?[] cells) => string.Join('\t', cells.Select(cell =>
        Identifier().Replace(computer.Hide(cell ?? ""), "*").ReplaceLineEndings("\\n").Replace('\t', ' ')));

    [GeneratedRegex("[0-9a-fA-F]{32}|[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}")]
    private static partial Regex Identifier();
}
