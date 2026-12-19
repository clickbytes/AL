using AL.Session.Contracts;

namespace AL.Desktop;

internal readonly record struct SessionTarget(Guid Id, long Epoch, long Activation);
internal sealed record SessionExtensionBinding(SessionController Controller, Connection Owner, SessionTarget Target,
    string Shell, int ProcessId)
{
    internal bool IsCurrent => Controller.HasExtensionTarget(this, foreground: true);

    internal bool IsForeground(Connection? owner, SessionTarget? writer) =>
        ReferenceEquals(Owner, owner) && writer == Target;

    internal bool CanStop(Connection? owner, SessionInfo? current) =>
        ReferenceEquals(Owner, owner) && (current?.Id != Target.Id ||
            current.Epoch == Target.Epoch && current.CanWrite && !current.Exited);
}

internal sealed class ExtensionTargetUnavailableException() :
    InvalidOperationException("The approved session writer is unavailable. Stop the activation and approve it again.");
