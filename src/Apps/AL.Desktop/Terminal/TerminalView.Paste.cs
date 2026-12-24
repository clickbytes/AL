namespace AL.Desktop;

/// <summary>While a paste is written, nothing else from this view may land inside it.</summary>
internal sealed partial class TerminalView
{
    private PasteRun? pasteRun;

    /// <summary>Writes one part of a paste or of a drop.</summary>
    internal Func<SessionController, SessionTarget, string, Task<bool>> PasteWrite { get; set; } =
        static (owner, target, part) => owner.WriteAsync(part, target);

    internal bool Pasting => pasteRun is { StillShown: true };

    internal PasteRun BeginPaste(CancellationTokenSource cancel)
    {
        FollowMouseSource();
        // Reports that were made before the paste stay before it.
        if (Outbox.Take() is { } reports) _ = Input?.Invoke(reports);
        Outbox.Hold();
        return pasteRun = new(this, sourceId, cancel);
    }

    internal sealed class PasteRun(TerminalView view, (Guid, Guid, long, long) source,
        CancellationTokenSource cancel) : IDisposable
    {
        /// <summary>The view still shows the terminal that the paste went to.</summary>
        internal bool StillShown => view.sourceId == source;
        internal void Cancel() => cancel.Cancel();

        public void Dispose()
        {
            if (view.pasteRun != this) return;
            view.pasteRun = null;
            if (StillShown) view.Outbox.Resume();
        }
    }
}
