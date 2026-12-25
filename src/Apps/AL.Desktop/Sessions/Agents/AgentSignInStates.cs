using AL.Agents;

namespace AL.Desktop;

/// <summary>
/// The last known sign-in state of each account, for every view that shows it. UI thread only, and it reports its
/// changes there.
/// </summary>
internal sealed class AgentSignInStates(AgentCatalog catalog, AgentSignInChecks checks)
{
    private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(5);

    /// <summary>The menus and the accounts pages of all windows share it.</summary>
    internal static AgentSignInStates Shared { get; } =
        new(AgentCatalog.BuiltIn, new AgentSignInChecks(AgentCatalog.BuiltIn));

    internal AgentSignInChecks Checks => checks;

    internal event Action<Guid> Changed
    {
        add => checks.Changed += value;
        remove => checks.Changed -= value;
    }

    internal AgentSignIn LastKnown(Guid profileId) => checks.LastKnown(profileId);

    /// <summary>Checks the account unless a recent result is known. Only an approved program runs.</summary>
    internal async Task RefreshStaleAsync(AgentProfile profile)
    {
        var row = await Task.Run(() => AgentAccountRow.Of(profile, catalog));
        checks.CheckIfOlderThan(row, Fresh);
    }
}
