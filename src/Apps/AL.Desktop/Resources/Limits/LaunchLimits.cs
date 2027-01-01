using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>Gives a new ordinary terminal the limits that Settings name. The host starts it without those.</summary>
internal static class LaunchLimits
{
    internal static async Task ApplyAsync(Connection owner, SessionInfo session, TerminalJobLimits limits,
        CancellationToken token)
    {
        // No limit asks for nothing: a write could only replace what the host chose.
        if (limits == TerminalJobLimits.None || !session.CanWrite) return;
        var applied = await owner.SetLimitsAsync(session.Id, session.Epoch, limits, token);
        if (InForceLimits.Of(applied) != limits)
            throw new InvalidOperationException("The host did not confirm the limits of the new terminal.");
    }
}
