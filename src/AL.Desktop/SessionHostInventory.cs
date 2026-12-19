using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed record SessionHostInventory(Guid Generation, int ProcessId, SessionInfo[] Sessions)
{
    internal bool IsCurrent(SessionController controller) =>
        controller.Generation == Generation && controller.OwnerProcessId == ProcessId;
}
