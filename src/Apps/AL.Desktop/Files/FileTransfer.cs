namespace AL.Desktop;

internal sealed record FileTransfer(string[] Sources, string Destination, bool Move)
{
    internal string Action => Move ? "Move" : "Copy";
    internal string Question => $"{Action} {(Sources.Length == 1 ? Sources[0] : $"{Sources.Length} files from {Path.GetDirectoryName(Sources[0])}")}" +
        $"\n\nto {Destination}?\n\nExisting files will be skipped.";

    /// <summary>Renames within a volume. Checks replace it to reach the move between volumes.</summary>
    internal Func<string, string, bool> Rename { get; init; } = SafeFileCopy.TryRename;

    /// <summary>Never overwrite. Report partial success so a later failure cannot hide an earlier move.</summary>
    /// <param name="percent">Receives how much of all bytes is done, on the thread that copies.</param>
    internal string Run(Action<int>? percent = null, CancellationToken cancellation = default)
    {
        LocalFiles.CheckFolder(Destination);
        var progress = new TransferProgress(Sources, percent);
        var completed = 0;
        var handled = 0;
        string? firstFailure = null;
        for (var index = 0; index < Sources.Length && !cancellation.IsCancellationRequested; index++)
        {
            var source = Sources[index];
            var name = Path.GetFileName(source);
            var target = Path.Combine(Destination, name);
            try
            {
                LocalFiles.CheckFile(source);
                if (Path.Exists(target)) firstFailure ??= $"{name} already exists in the destination.";
                else
                {
                    Transfer(source, target, bytes => progress.Within(index, bytes), cancellation);
                    completed++;
                }
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { break; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                firstFailure ??= $"{name} — {error.Message}";
            }
            handled++;
            progress.Finished(index);
        }
        var result = $"{(Move ? "Moved" : "Copied")} {completed} of {Sources.Length} to {Destination}.";
        if (handled < Sources.Length) result = "Cancelled. " + result;
        return firstFailure is null ? result : $"{result} {firstFailure}";
    }

    private void Transfer(string source, string target, Action<long> copied, CancellationToken cancellation)
    {
        if (Move && Rename(source, target)) return;
        SafeFileCopy.Copy(source, target, copied, cancellation);
        if (!Move) return;
        // The copy is whole and has its name. Only now does the original go.
        try { SafeFileCopy.Remove(source); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new IOException("copied, but the original could not be removed: " + error.Message, error);
        }
    }
}
