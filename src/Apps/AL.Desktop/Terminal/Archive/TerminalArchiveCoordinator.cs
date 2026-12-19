using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed class TerminalArchiveCoordinator(Func<TerminalArchiveStore> storage)
{
    internal async Task<bool> SaveAsync(Guid workspace, SessionController owner, SessionTarget target,
        TerminalFrame frame, Func<bool> stillSelected)
    {
        if (!stillSelected() || owner.ActiveWriter != target) return false;
        var live = await owner.ReadSessionHostInventoryAsync(CancellationToken.None);
        if (!stillSelected() || owner.ActiveWriter != target || live is null || !live.IsCurrent(owner) ||
            !live.Sessions.Any(s => s.Id == target.Id && s.Epoch == target.Epoch && s.CanWrite && !s.Exited))
            return false;
        var text = TerminalArchiveMaintenance.Capture(frame);
        await Task.Run(() => storage().Save(workspace, text));
        return true;
    }

    internal Task<ArchivedTerminal?> ReadAsync(Guid workspace) => Task.Run(() => storage().Read(workspace));
    internal Task DeleteAsync(Guid workspace) => Task.Run(() => storage().Delete(workspace));
}
