namespace AL.Desktop;

internal sealed record FileTransfer(string[] Sources, string Destination, bool Move)
{
    internal string Action => Move ? "Move" : "Copy";
    internal string Question => $"{Action} {(Sources.Length == 1 ? Sources[0] : $"{Sources.Length} files from {Path.GetDirectoryName(Sources[0])}")}" +
        $"\n\nto {Destination}?\n\nExisting files will be skipped.";

    /// <summary>Never overwrite. Report partial success so a later failure cannot hide an earlier move.</summary>
    internal string Run(Action<int>? processed = null, Action<string>? starting = null)
    {
        LocalFiles.CheckFolder(Destination);
        var completed = 0;
        var examined = 0;
        string? firstFailure = null;
        foreach (var source in Sources)
        {
            var name = Path.GetFileName(source);
            starting?.Invoke(name);
            var target = Path.Combine(Destination, name);
            try
            {
                LocalFiles.CheckFile(source);
                if (Path.Exists(target))
                {
                    firstFailure ??= $"{name} already exists in the destination.";
                    continue;
                }
                if (Move) File.Move(source, target);
                else File.Copy(source, target);
                completed++;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                firstFailure ??= $"{name} — {error.Message}";
            }
            finally { processed?.Invoke(++examined); }
        }
        var result = $"{(Move ? "Moved" : "Copied")} {completed} of {Sources.Length} to {Destination}.";
        return firstFailure is null ? result : $"{result} {firstFailure}";
    }
}
