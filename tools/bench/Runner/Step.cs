namespace AL.Bench;

/// <summary>One measurement: on which side the command runs, in which folder, and the command.</summary>
internal sealed record Step(bool InAl, string Folder, string Command)
{
    /// <summary>A line is "al" or "plain", the folder and the command, separated by tabs.</summary>
    internal static Step[] Read(string file) =>
        File.ReadAllLines(file).Where(line => line.Length != 0).Select(Parse).ToArray();

    private static Step Parse(string line) =>
        line.Split('\t', 3) is [("al" or "plain") and var side, var folder, var command]
            ? new(side == "al", folder, command)
            : throw new InvalidDataException($"Not a step: {line}");
}
