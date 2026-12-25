namespace AL.Desktop;

/// <summary>
/// What <see cref="SavedLayoutTerminals"/> last answered, for the count in the status bar and the Explorer rows. Ending
/// and closing read afresh.
/// </summary>
internal sealed class SavedTerminalsCache(Action changed)
{
    // What the saved terminals were read for. A change of it reads them again.
    private string? readFor;

    internal IReadOnlySet<Guid> Known { get; private set; } = new HashSet<Guid>();

    internal void Invalidate() => readFor = null;

    /// <param name="wanted">False once the window is closing, when the answer has no use.</param>
    internal void Refresh(Guid generation, IReadOnlySet<Guid> open, IEnumerable<Guid> hosted, Func<bool> wanted)
    {
        var key = $"{PendingFinalSaves.Ended} {string.Join(' ', open.Order().Prepend(generation).Concat(hosted))}";
        if (key == readFor) return;
        readFor = key;
        _ = UiCommand.RunAsync(async () =>
        {
            // A read that fails keeps what was known.
            if (await SavedLayoutTerminals.TryReadAsync(generation, open) is not { } read ||
                !wanted() || readFor != key) return;
            Known = read;
            changed();
        }, "Count terminals in background");
    }
}
