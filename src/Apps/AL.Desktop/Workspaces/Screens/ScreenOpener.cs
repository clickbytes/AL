using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>One entry point per window. Shell choice and grid size follow the current settings and active pane.</summary>
internal sealed class ScreenOpener(SessionController host, WindowPhases phases, LaunchDefaults defaults,
    Func<ShellStarter> shells, Func<string?> blocker, Func<(int Columns, int Rows)> grid,
    Action leavePage, Action<string> refuse, ScreenOpening opening) : IScreenOpener
{
    public string? Blocker => blocker();
    public (int Columns, int Rows) StartingGrid => grid();

    public async Task<SessionInfo?> OpenShellAsync(string? shell, string? folder)
    {
        if (phases.IsClosing || phases.IsOpeningScreen || !host.Connected || host.Busy) return null;
        shell ??= defaults.ShellFrom(host.Shells);
        if (shell is null) return null;
        if (!ShellSelection.CanStart(shell, host.Shells))
        {
            refuse($"{WorkspaceStyle.ProfileLabel(shell)} is unavailable. Choose a default shell in Settings.");
            return null;
        }
        return await OpenAsync(PaneStart.Shell(shell, defaults.Domain, shells(), folder, StartingGrid));
    }

    public Task<SessionInfo?> OpenAsync(PaneStart start, Action<Pane>? installed = null, Action<string>? notStarted = null)
    {
        leavePage();
        return opening.OpenAsync(start, installed, notStarted);
    }
}
