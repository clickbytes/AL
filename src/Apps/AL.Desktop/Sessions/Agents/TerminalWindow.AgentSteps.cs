using AL.Agents;
using AL.Discovery;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Platform.Storage;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    // One start in one window, bound to the host and domain that were current when it was asked for.
    private sealed class AgentStartSteps(TerminalWindow window, Guid? paneId) : IAgentStartSteps
    {
        private readonly Guid generation = window.controller.Generation;
        private readonly string? domain = window.preferredDomain;

        public bool Current => !window.closing && window.controller.Connected &&
            window.controller.Generation == generation;

        public void Say(string message) => window.SayAgent(message);

        public Task<AgentProfile?> FindProfileAsync(Guid id) =>
            Task.Run(() => AgentProfileStore.OpenDefault().Find(id));

        public Task<bool> SupportsAgentsAsync() => window.controller.SupportsAgentsAsync();

        public Task<CliCandidate?> FindExecutableAsync(IAgentAdapter adapter) => Task.Run(() =>
            AgentExecutables.Find(adapter, DiscoveryController.PathEntries(), DiscoveryController.PathExtensions()));

        public async Task<CliCandidate?> ChooseExecutableAsync(IAgentAdapter adapter)
        {
            if (!await window.ConfirmAsync($"Locate {adapter.DisplayName}?",
                $"{adapter.DisplayName} was not found on PATH. Choose {adapter.ExecutableName}.exe for review.",
                "Choose executable", ConfirmationKind.Neutral) || !Current) return null;
            return await window.PickCliAsync();
        }

        public Task<CliApprovalSnapshot?> PrepareAsync(CliCandidate candidate) => Task.Run(() =>
            CliDiscovery.PrepareApproval(candidate, DiscoveryController.PathEntries(), DiscoveryController.PathExtensions()));

        public async Task<CliApprovalChange> CompareAsync(CliApprovalSnapshot snapshot) =>
            (await RememberedApprovals.Open().CompareAsync(snapshot)).Change;

        public async Task<string?> ReviewAsync(CliApprovalSnapshot snapshot, string folder) =>
            (await window.ReviewAgentAsync(snapshot, folder))?.WorkingDirectory;

        public Task<CliApproval?> ApproveAsync(CliApprovalSnapshot snapshot) => Task.Run(() =>
            CliDiscovery.Approve(snapshot, DiscoveryController.PathEntries(), DiscoveryController.PathExtensions()));

        public async Task<string?> KnownFolderAsync()
        {
            var owner = window.ActiveController;
            if (owner.Current is not { Exited: false } live || owner.Generation == Guid.Empty) return null;
            var folder = TerminalFolders.Suggest(live.Shell, owner.Frame) ??
                await TerminalFolders.ResolveAsync(new WorkspaceSessionLink(owner.Generation, live.Id), "");
            return RecoveryFolder.IsAvailable(folder) ? folder : null;
        }

        public async Task<string?> ChooseFolderAsync(IAgentAdapter adapter)
        {
            if (!window.StorageProvider.CanPickFolder) return null;
            var folders = await window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = $"Choose a working folder for {adapter.DisplayName}", AllowMultiple = false
            });
            if (folders.Count == 0) return null;
            using var folder = folders[0];
            return folder.TryGetLocalPath();
        }

        public Task<IReadOnlyList<SessionProfile>?> ReadSessionProfilesAsync() =>
            window.controller.TryReadSessionProfilesAsync();

        public Task<bool> ConfirmSharedLoginAsync(IAgentAdapter adapter) => window.ConfirmAsync("Account already in use",
            $"A running terminal already uses this {adapter.DisplayName} account. If both refresh the sign-in at " +
            "the same time, both can lose it and you have to sign in again.", "Start anyway", ConfirmationKind.Neutral);

        public async Task<SessionInfo?> StartAsync(AgentLaunch launch, CliApproval approval, string folder)
        {
            Task<SessionInfo?> CreateAsync(SessionController owner, (int, int) grid) => owner.CreateAgentAsync(
                launch.ProfileId, approval, launch.Start, launch.ConversationId, folder, grid, domain);
            if (paneId is { } pane)
                return await window.StartAgentInPaneAsync(pane, launch.ProfileId, owner => CreateAsync(owner, (80, 24)));
            if (!await PrepareScreenAsync()) return null;
            return await CreateAsync(window.controller, window.terminal.GridSize);
        }

        public string? DefaultShell =>
            (window.defaultShell ?? WorkspaceTabs.Preferred(window.controller.Shells)) is { } shell &&
            window.controller.Shells.Contains(shell) ? shell : null;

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
