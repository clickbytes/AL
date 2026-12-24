using AL.Session.Contracts;
using AL.Workspaces;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private AgentStartSteps AgentSteps(Guid? paneId) => new(new AgentStartWindow(this, paneId),
        new AgentStartDialogs(CliDialogs, SayAgent), preferredDomain);

    // One start in this window, bound to the host that was current when it was asked for.
    private sealed class AgentStartWindow(TerminalWindow window, Guid? paneId) : IAgentStartWindow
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

        public void Say(string message) => window.SayAgent(message);

        public Task<bool> SupportsAgentsAsync() => window.controller.SupportsAgentsAsync();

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
            if (paneId is { } pane)
                return await window.StartAgentInPaneAsync(pane, account, owner => create(owner, (80, 24)));
            if (!await PrepareScreenAsync()) return null;
            return await create(window.controller, window.terminal.GridSize);
        }

        public string? DefaultShell =>
            (window.defaultShell ?? WorkspaceTabs.Preferred(window.controller.Shells)) is { } wanted
                ? ShellSelection.ForAccount(wanted, window.controller.Shells) : null;

        public async Task<SessionInfo?> StartShellAsync(Guid profileId, string shell, string? folder)
        {
            if (!await PrepareScreenAsync()) return null;
            return await window.controller.CreateAgentShellAsync(profileId, shell, folder, window.terminal.GridSize, domain);
        }

        private async Task<bool> PrepareScreenAsync()
        {
            if (!await window.tools.ReturnToTerminalAsync() || !Current) return false;
            // The host call would be dropped without a word.
            if (window.controller.Busy)
            {
                Say("Wait for the current host operation to finish.");
                return false;
            }
            window.ClearRestoredSelection();
            return true;
        }
    }
}
