namespace AL.Desktop;

/// <summary>Percent of the bytes of a transfer, or of its files when all of them are empty.</summary>
internal sealed class TransferProgress
{
    private readonly long[] sizes;
    private readonly long total;
    private readonly Action<int>? percent;
    private long done;

    internal TransferProgress(string[] sources, Action<int>? percent)
    {
        sizes = sources.Select(Size).ToArray();
        total = sizes.Sum();
        this.percent = percent;
    }

    internal void Within(int index, long bytes) => Report(done + Math.Min(bytes, sizes[index]), index);

    internal void Finished(int index)
    {
        done += sizes[index];
        Report(done, index + 1);
    }

    private void Report(long bytes, int files) =>
        percent?.Invoke(total > 0 ? (int)(100d * bytes / total) : 100 * files / sizes.Length);

    // A file that cannot be read fails by itself later and counts as empty here.
    private static long Size(string path)
    {
        try { return new FileInfo(path).Length; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return 0; }
    }
}
