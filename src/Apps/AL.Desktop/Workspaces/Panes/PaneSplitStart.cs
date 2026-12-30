using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>What a new pane starts, and what happens to it when no pane can show it.</summary>
/// <param name="Create">
/// Creates the terminal on the given connection, and returns null when nothing started. The function says whether the
/// split is still wanted.
/// </param>
/// <param name="Unplaced">Said when the terminal started and no pane shows it.</param>
/// <param name="ClosesUnplaced">Ends a terminal without a pane. Otherwise it stays in Overview.</param>
internal sealed record PaneSplitStart(Func<SessionController, Func<bool>, Task<SessionInfo?>> Create, string Unplaced,
    bool ClosesUnplaced = false)
{
    internal static PaneSplitStart Shell(string shell, string? domain, ShellStarter starter, string? folder = null) => new(
        (creator, wanted) => starter.StartAsync(creator, new(shell, folder, domain), (80, 24), stillWanted: wanted),
        "Could not split. The new terminal is available in Explorer.");

    internal static PaneSplitStart Ssh(SshDestination destination, string? domain) => new(
        (creator, _) => creator.CreateSshAsync(destination, (80, 24), domain),
        "Could not show the new SSH pane. The new terminal was closed.", ClosesUnplaced: true);

    internal static PaneSplitStart Agent(Guid account,
        Func<SessionController, (int, int), Task<SessionInfo?>> create) => new(async (creator, _) =>
        {
            // Remembered before the host reports it, so a layout saved now already names the account.
            if (await create(creator, (80, 24)) is not { } started) return null;
            AgentSessionProfiles.Shared.Remember(started.Id, account);
            return started;
        }, "The agent started, but no pane could show it. Open it from Explorer.");
}
