using AL.Session.Contracts;

namespace AL.Desktop;

internal static class SessionControl
{
    internal static async Task<View?> RequestAsync(Connection owner, SessionInfo session, bool onlyIfFree,
        CancellationToken token)
    {
        var grant = onlyIfFree
            ? await owner.ClaimAsync(session.Id, session.Epoch, token)
            : await owner.TakeAsync(session.Id, session.Epoch, token);
        if (!grant.CanWrite || grant.Id != session.Id) return null;
        var view = await owner.ReadAsync(session.Id, -1, token);
        return view.Session.Id == session.Id && view.Session.Epoch >= grant.Epoch ? view : null;
    }
}
