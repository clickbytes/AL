using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>Starts an agent on its own connection and leaves it running, so that a pane can attach to it.</summary>
internal static class PaneAgentLauncher
{
    internal static async Task<SessionInfo?> StartAsync(Guid account, Guid generation, AgentSessionProfiles profiles,
        Func<bool> current, Func<SessionController, Task<SessionInfo?>> create, Action<string> refused,
        SessionReport said, Func<SessionController>? open = null)
    {
        await using var creator = open?.Invoke() ?? new SessionController();
        using var reports = new ForwardedReports(creator, said);
        await creator.StartAsync();
        if (!creator.Connected)
        {
            refused(creator.Message);
            return null;
        }
        if (creator.Generation != generation || !current())
        {
            refused("The saved pane or its session host changed. Nothing was started.");
            return null;
        }
        if (await create(creator) is not { } started)
        {
            refused(creator.Message);
            return null;
        }
        // Remembered before the host reports it, so a layout saved now already names the account.
        profiles.Remember(started.Id, account);
        await creator.DetachAsync();
        return started;
    }
}
