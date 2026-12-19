namespace AL.Desktop;

// Keep the exact original lease for the duration of a move. An observer never
// acquires control on rollback. A writer may only reclaim a still free terminal.
internal sealed class ScreenMoveSource(SessionController controller, WorkspaceTab source)
{
    internal Guid Generation { get; } = controller.Generation;
    private readonly SessionTarget? originalWriter = controller.ActiveWriter;
    private readonly long? originalEpoch = controller.Current?.Epoch;
    internal bool Detached { get; private set; }

    internal async Task ReleaseAsync()
    {
        if (source.IsRestored) return;
        if (controller.Generation != Generation || controller.Current is not { Exited: false } live ||
            live.Id != source.SessionId || live.Epoch != originalEpoch ||
            controller.ActiveWriter != originalWriter || controller.Busy)
            throw new InvalidOperationException("The source terminal changed.");
        try { await controller.DetachAsync(source.SessionId); }
        finally { Detached = controller.Connected && controller.Generation == Generation && controller.Current is null; }
        if (!Detached) throw new InvalidOperationException("Could not release the original terminal.");
    }

    internal async Task RollbackAsync(Func<bool> stillAvailable, Func<bool> restoreLayout)
    {
        if (!Detached || !stillAvailable() || !controller.Connected || controller.Generation != Generation ||
            controller.Current is not null) return;
        await controller.AttachAsync(source.SessionId, keepTabs: true, expectedGeneration: Generation);
        if (controller.Generation != Generation || controller.Current?.Id != source.SessionId || !restoreLayout()) return;
        if (originalWriter.HasValue) await controller.ClaimIfFreeAsync();
    }
}
