using AL.Session.Contracts;

namespace AL.Desktop;

// Owns the session that an SSH reconnect created until a pane shows it.
internal sealed class SshSessionLease(Func<SessionInfo?> held, Func<Guid, long, Task> close)
{
    private Guid? owned;

    internal void Created(SessionInfo session) => owned = session.Id;

    internal void Shown() => owned = null;

    // True when it closed a session that no pane took. Another writer's session stays.
    internal async Task<bool> CloseAbandonedAsync()
    {
        if (owned is not { } id || held() is not { CanWrite: true, Exited: false } session || session.Id != id) return false;
        owned = null;
        await close(session.Id, session.Epoch);
        return true;
    }
}
