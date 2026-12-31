using AL.Session.Client;
using AL.Session.Contracts;

namespace AL.Desktop;

internal static class SessionControl
{
    internal static async Task<View?> RequestAsync(Connection owner, SessionInfo session, bool onlyIfFree,
        CancellationToken token)
    {
        SessionInfo grant;
        try
        {
            grant = onlyIfFree
                ? await owner.ClaimAsync(session.Id, session.Epoch, token)
                : await owner.TakeAsync(session.Id, session.Epoch, token);
        }
        catch (SessionProtocolException stale) when (onlyIfFree && stale.Code == SessionErrorCodes.StaleEpoch)
        {
            // The previous writer disconnected between attach and claim. A fresh claim is
            // still conditional on vacancy. Never retry a user's explicit takeover.
            var fresh = await owner.ReadAsync(session.Id, -1, token);
            if (fresh.Session.Id != session.Id || fresh.Session.Exited || fresh.Session.Epoch <= session.Epoch)
                return null;
            if (fresh.Session.CanWrite) return fresh;
            try { grant = await owner.ClaimAsync(session.Id, fresh.Session.Epoch, token); }
            catch (SessionProtocolException changed) when (changed.Code == SessionErrorCodes.StaleEpoch) { return null; }
        }
        if (!grant.CanWrite || grant.Id != session.Id) return null;
        var view = await owner.ReadAsync(session.Id, -1, token);
        return view.Session.Id == session.Id && view.Session.Epoch >= grant.Epoch ? view : null;
    }
}
