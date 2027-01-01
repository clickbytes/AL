using AL.Agents;
using AL.Desktop;
using AL.Discovery;
using AL.Session.Contracts;

/// <summary>The stand-in steps and files of the start checks, and what every one of them uses.</summary>
internal static class AgentStartStandIns
{
    internal static IAgentAdapter Adapter(string id) => AgentCatalog.BuiltIn.Find(id)!;

    internal static void Expect(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }

    internal sealed class Files(string root)
    {
        internal string Folder { get; } = Directory.CreateDirectory(Path.Combine(root, "work")).FullName;

        internal CliCandidate Executable(string adapter)
        {
            var path = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "tools")).FullName, adapter + ".exe");
            if (!File.Exists(path)) File.WriteAllBytes(path, [0]);
            return CliDiscovery.ManualCandidate(adapter, path)!;
        }

        internal Steps Steps(string adapter) => new(Executable(adapter), Folder)
        {
            Profile = new(Guid.NewGuid(), "Work", adapter, new ConfigDirectoryAccount(Folder))
        };
    }

    internal sealed class Steps(CliCandidate executable, string folder) : IAgentStartSteps
    {
        internal List<string> Log { get; } = [];
        internal AgentProfile? Profile;
        internal Exception? ProfileFailure;
        internal bool OnPath = true, Approved = true, Proceed = true, ChosenBefore = true;
        internal string? Suggested;
        internal CliCandidate? Chosen;
        internal CliCandidate? Prepared;
        internal CliApprovalChange Change = CliApprovalChange.Unchanged;
        internal string? Reviewed = folder, Known = folder, Picked = folder, StartedIn, CloseAt;
        internal IReadOnlyList<SessionProfile>? Live = [];
        internal AgentLoginSettings Project = new([]);
        internal Task Hold = Task.CompletedTask;
        internal int Starts;
        internal string? LastRun;
        internal bool Accepted;
        internal AgentLoginSettings? Remembered;
        internal string Message = "";

        public bool Current { get; private set; } = true;
        public string? DefaultShell => "pwsh";
        public void Say(string message, NoticeSeverity severity) => Message = message;

        private async Task<T> Call<T>(string name, T result)
        {
            Log.Add(name);
            await Hold;
            if (CloseAt == name) Current = false;
            return result;
        }

        private static CliApproval Approval(CliApprovalSnapshot snapshot) => new(snapshot.Candidate, snapshot.Identity);

        public Task<AgentProfile?> FindProfileAsync(Guid id) => ProfileFailure is { } failure
            ? Task.FromException<AgentProfile?>(failure) : Call("profile", Profile);
        public Task<CliCandidate?> FindExecutableAsync(IAgentAdapter adapter) => Call("path", OnPath ? executable : null);
        public Task<CliCandidate?> ChooseExecutableAsync(IAgentAdapter adapter, string? unusable) => Call("choose", Chosen);
        public Task ReplaceRememberedAsync(string unusable, CliApprovalSnapshot approved) => Call("replace", true);
        public Task<CliApprovalSnapshot?> PrepareAsync(CliCandidate candidate)
        {
            Prepared = candidate;
            return Call<CliApprovalSnapshot?>("prepare", new(candidate, new(1, DateTime.UnixEpoch, "")));
        }
        public Task<CliApprovalChange> CompareAsync(CliApprovalSnapshot snapshot) => Call("compare", Change);
        public Task<string?> ReviewAsync(CliApprovalSnapshot snapshot, string directory) => Call("review", Reviewed);
        public Task<CliApproval?> ApproveAsync(CliApprovalSnapshot snapshot) =>
            Call("approve", Approved ? Approval(snapshot) : null);
        public Task<AgentLoginSettings> ReadProjectSettingsAsync(IAgentAdapter adapter, string directory) => Call("project", Project);
        public Task<bool> ConfirmProjectSettingsAsync(IAgentAdapter adapter, AgentLoginSettings found) => Call("override", Proceed);
        public Task<bool> AcceptedProjectSettingsAsync(IAgentAdapter adapter, string directory, AgentLoginSettings found) =>
            Call("accepted", Accepted);
        public Task RememberProjectSettingsAsync(IAgentAdapter adapter, string directory, AgentLoginSettings found)
        {
            Remembered = found;
            return Call("remember", true);
        }
        public Task<string?> LastRunFolderAsync(Guid profileId) => Call("last", LastRun);
        public Task<string?> KnownFolderAsync() => Call("known", Known);
        public Task<bool> ChoseFolderBeforeAsync(string directory) => Call("chosen", ChosenBefore);
        public Task<string?> ChooseFolderAsync(IAgentAdapter adapter, string? suggested = null)
        {
            Suggested = suggested;
            return Call("folder", Picked);
        }
        public Task<IReadOnlyList<SessionProfile>?> ReadSessionProfilesAsync() => Call("live", Live);
        public Task<bool> ConfirmSharedLoginAsync(IAgentAdapter adapter) => Call("confirm", Proceed);

        public Task<SessionInfo?> StartAsync(AgentLaunch launch, CliApproval approval, string directory)
        {
            Starts++;
            StartedIn = directory;
            return Call<SessionInfo?>("start", Session(launch.ProfileId));
        }

        public Task<SessionInfo?> StartShellAsync(Guid profileId, string shell, string? directory)
        {
            Starts++;
            return Call<SessionInfo?>("shell", Session(profileId));
        }

        private static SessionInfo Session(Guid id) => new(id, "claude", 1, 1, 1, true, false);
    }
}
