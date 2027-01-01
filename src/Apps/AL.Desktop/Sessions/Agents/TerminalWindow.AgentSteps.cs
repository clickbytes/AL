using AL.Agents;
using AL.Discovery;
using AL.Session.Contracts;
using AL.Workspaces;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    /// <summary>Creates the agent and shows it somewhere other than a new screen. Null after the reason was said.</summary>
    private delegate Task<SessionInfo?> AgentPlace(Guid account,
        Func<SessionController, (int, int), Task<SessionInfo?>> create);

    /// <summary>Replace the questions and the search for the CLI in a probe.</summary>
    internal IAgentStartDialogs? StartDialogs { get; set; }
    internal Func<IAgentAdapter, CliCandidate?>? StartLookup { get; set; }
    internal bool StartingAgent => discoveringCli;

    private AgentStartSteps AgentSteps(AgentPlace? place, Action<string> progress) => new(new AgentStartWindow(this, place, progress),
        StartDialogs ?? new AgentStartDialogs(CliDialogs, Refuse), preferredDomain, StartLookup);

    // One start in this window, bound to the host that was current when it was asked for.
    private sealed class AgentStartWindow(TerminalWindow window, AgentPlace? place, Action<string>? progress = null) : IAgentStartWindow
    {
        private readonly Guid generation = window.controller.Generation;
        private readonly string? domain = window.preferredDomain;
        private readonly Guid workspace = window.Workspace.Id;

        public async Task<string?> ProposedFolderAsync()
        {
            var owner = window.ActiveController;
            var reported = owner.Current is { Exited: false } && owner.Generation != Guid.Empty
                ? await TerminalFolders.ReportedAsync(owner.ReadPromptsAsync) : null;
            return RecoveryFolder.IsAvailable(reported) ? reported : await ProjectFolders.ProposedForAsync(workspace);
        }

        public Task StartedAsync(Guid run) => AgentRunRecords.AssignAsync(run, workspace);

        public bool Current => !window.closing && window.controller.Connected &&
            window.controller.Generation == generation;

        public void Say(string message, NoticeSeverity severity) => window.SayAgent(message, severity);

        public async Task<string?> KnownFolderAsync()
        {
            var owner = window.ActiveController;
            if (owner.Current is not { Exited: false } live || owner.Generation == Guid.Empty) return null;
            var folder = TerminalFolders.Suggest(live.Shell, owner.Frame) ??
                await TerminalFolders.ResolveAsync(new WorkspaceSessionLink(owner.Generation, live.Id), "");
            return RecoveryFolder.IsAvailable(folder) ? folder : null;
        }

        public Task<bool> ChoseFolderBeforeAsync(string folder) => ChosenAgentFolders.ContainsAsync(workspace, folder);

        public Task<IReadOnlyList<SessionProfile>?> ReadSessionProfilesAsync() =>
            window.controller.TryReadSessionProfilesAsync();

        public async Task<SessionInfo?> LaunchAsync(Guid account,
            Func<SessionController, (int, int), Task<SessionInfo?>> create)
        {
            progress?.Invoke("Starting agent process…");
            if (place is not null) return await place(account, create);
            if (!PrepareScreen()) return null;
            return await window.OpenScreenAsync(
                PaneStart.Agent(account, window.Services.SessionProfiles, create, window.StartingGrid));
        }

        public string? DefaultShell =>
            (window.defaultShell ?? WorkspaceTabs.Preferred(window.controller.Shells)) is { } wanted
                ? ShellSelection.ForAccount(wanted, window.controller.Shells) : null;

        public async Task<SessionInfo?> StartShellAsync(Guid profileId, string shell, string? folder)
        {
            if (!PrepareScreen()) return null;
            progress?.Invoke("Starting account shell…");
            var grid = window.StartingGrid;
            return await window.OpenScreenAsync(new PaneStart(
                (creator, _) => creator.CreateAgentShellAsync(profileId, shell, folder, grid, domain),
                PaneStart.NoScreen));
        }

        private bool PrepareScreen()
        {
            window.tools.ReturnToTerminal();
            if (!Current) return false;
            // The host call would be dropped without a word.
            if (window.controller.Busy)
            {
                Say("Wait for the current host operation to finish.", NoticeSeverity.Warning);
                return false;
            }
            return true;
        }
    }
}
