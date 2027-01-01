using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>Starts a new screen for an account with the grid and shell selected at the time of the launch.</summary>
internal sealed class AgentLaunchScreens(IScreenOpener opener, INavigator navigator, AgentSessionProfiles profiles,
    LaunchDefaults defaults)
{
    internal string? Domain => defaults.Domain;

    internal string? DefaultShell(IReadOnlyList<string> offered) =>
        defaults.ShellFrom(offered) is { } wanted ? ShellSelection.ForAccount(wanted, offered) : null;

    internal bool Prepare(Func<bool> current, Func<bool> busy, Action<string, NoticeSeverity> say)
    {
        navigator.LeavePage();
        if (!current()) return false;
        if (!busy()) return true;
        say("Wait for the current host operation to finish.", NoticeSeverity.Warning);
        return false;
    }

    internal Task<SessionInfo?> AgentAsync(Guid account, Func<SessionController, (int, int), Task<SessionInfo?>> create) =>
        opener.OpenAsync(PaneStart.Agent(account, profiles, create, opener.StartingGrid));

    internal Task<SessionInfo?> ShellAsync(Guid profileId, string shell, string? folder, string? domain)
    {
        var grid = opener.StartingGrid;
        return opener.OpenAsync(new PaneStart(
            (creator, _) => creator.CreateAgentShellAsync(profileId, shell, folder, grid, domain), PaneStart.NoScreen));
    }
}
