namespace AL.Desktop;

/// <param name="Delivered">Parts whose write succeeded.</param>
internal readonly record struct PasteResult(int Delivered, int Total, bool Cancelled)
{
    internal bool Complete => Delivered == Total;
}

/// <summary>Writes the parts of a paste in order. It stops at the first failed write and never repeats one.</summary>
internal static class PasteSender
{
    internal static async Task<PasteResult> SendAsync(PasteParts paste, Func<string, Task<bool>> write,
        Action<int>? progress = null, CancellationToken stop = default)
    {
        var delivered = 0;
        var failed = false;
        while (delivered < paste.Parts.Count && !stop.IsCancellationRequested)
        {
            if (!await write(paste.Parts[delivered]))
            {
                failed = true;
                break;
            }
            delivered++;
            progress?.Invoke(delivered);
        }
        if (paste.Closing(delivered, failed) is { } closing) await write(closing);
        return new(delivered, paste.Parts.Count, !failed && delivered < paste.Parts.Count);
    }
}
