using System.IO.Pipes;
using AL.Agents;
using AL.Desktop;
using AL.Discovery;
using AL.Session.Client;
using AL.Session.Contracts;
using AL.Session.Transport;
using AL.Workspaces;

/// <summary>The shared shell list: what is offered, requested, saved and started, against a scripted host.</summary>
internal static class ShellChecks
{
    private static readonly string[] OldHost = ["powershell", "cmd"];
    private static readonly string[] NewHost =
        ["pwsh", "pwsh+profile", "powershell", "powershell+profile", "cmd", "cmd+profile", "git-bash", "git-bash+profile", "wsl"];

    internal static async Task RunAsync()
    {
        CheckSelection();
        CheckAccountShells();
        CheckLayouts();
        CheckPromptSuggestions();
        if (!OperatingSystem.IsWindows()) return;
        var folder = Directory.CreateTempSubdirectory("al-shells-");
        var passed = false;
        // Starts read preferences and approvals. Keep both away from the user's own.
        var previous = Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE");
        Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", Guid.NewGuid().ToString("D"));
        try
        {
            CheckPreferences(folder.FullName);
            await CheckRequestedNamesAsync(folder.FullName);
            await CheckMissingShellsAsync();
            await CheckRestoredAccountRefusalAsync(folder.FullName);
            await CheckCustomShellAsync(folder.FullName);
            passed = true;
            Console.WriteLine("PASS shell list, startup file requests, layouts, missing shells and the custom shell");
        }
        finally
        {
            Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", previous);
            if (passed) folder.Delete(true);
            else Console.WriteLine($"Test data kept in {folder.FullName}");
        }
    }

    private static void CheckSelection()
    {
        var listed = ShellSelection.Listed(NewHost);
        Check(listed.SequenceEqual(["pwsh", "powershell", "cmd", "git-bash", "wsl"]), "profile names are not listed");
        Check(ShellSelection.Listed(OldHost).SequenceEqual(OldHost), "an old host is listed as it is");
        Check(WorkspaceTabs.Preferred(NewHost) == "pwsh" && WorkspaceTabs.Preferred(OldHost) == "powershell" &&
            WorkspaceTabs.Preferred(["cmd", "cmd+profile", "pwsh"]) == "pwsh" &&
            WorkspaceTabs.Preferred(["git-bash", "cmd"]) == "cmd" && WorkspaceTabs.Preferred(["wsl", "git-bash"]) == "git-bash" &&
            WorkspaceTabs.Preferred(["cmd", "custom"]) == "cmd" && WorkspaceTabs.Preferred(["bash", "pwsh"]) == "bash",
            "the preference order");
        Check(ShellSelection.Offered(listed, false).SequenceEqual(listed) &&
            ShellSelection.Offered(listed, true)[^1] == "custom" && ShellSelection.Offered([], true).Count == 0,
            "the custom shell is offered once it is set");
        Check(ShellSelection.Request("cmd", true, NewHost) == "cmd+profile" && ShellSelection.Request("cmd", false, NewHost) == "cmd" &&
            ShellSelection.Request("cmd", true, OldHost) == "cmd" && ShellSelection.Request("wsl", true, NewHost) == "wsl",
            "the requested name");
        Check(new ShellProfileChoices(ShellSelection.Offered(listed, true), null) is { Automatic: "pwsh" } choices &&
            choices.Profiles.All(profile => !profile.Id.Contains('+')), "default shell choices");
        Check(WorkspaceStyle.ProfileLabel("git-bash") == "Git Bash" && WorkspaceStyle.ProfileLabel("wsl") == "WSL" &&
            WorkspaceStyle.ProfileLabel("custom") == "Custom shell" && WorkspaceStyle.ProfileLabel("pwsh") == "PowerShell 7",
            "shell names");
    }

    private static void CheckAccountShells()
    {
        Check(ShellSelection.AccountRefusal("wsl")!.StartsWith("WSL cannot use an agent account", StringComparison.Ordinal) &&
            ShellSelection.AccountRefusal("custom") is not null &&
            KnownShells.BuiltIn.Where(shell => shell.Id != "wsl").All(shell => ShellSelection.AccountRefusal(shell.Id) is null),
            "which shells use an account");
        Check(ShellSelection.ForAccount("wsl", ["wsl", "git-bash", "cmd"]) == "cmd" &&
            ShellSelection.ForAccount("custom", ["powershell", "cmd"]) == "powershell" &&
            ShellSelection.ForAccount("git-bash", ["cmd", "git-bash"]) == "git-bash" &&
            ShellSelection.ForAccount("git-bash", ["cmd"]) is null &&
            ShellSelection.ForAccount("wsl", ["wsl"]) == "wsl", "a default that cannot use an account");
    }

    private static async Task CheckRestoredAccountRefusalAsync(string folder)
    {
        var account = new AgentProfile(Guid.NewGuid(), "Work", "claude", new ConfigDirectoryAccount(folder));
        foreach (var id in new[] { "wsl", "custom" })
        {
            var host = new ScriptedHost(["cmd", "wsl"]);
            var message = "";
            WorkspaceSessionLink? link = null;
            await host.RunAsync(async open => link = await SavedProfileLauncher.StartAsync(
                Pane(id) with { AgentProfileId = account.Id }, "", null, host.Generation, () => true,
                new ScreenProfileRecovery(), text => message = text, open, () => [account]));
            Check(link is null && host.Created.Count == 0 && message == ShellSelection.AccountRefusal(id),
                $"a restored {id} pane with an account is refused: {message}");

            await host.RunAsync(async open =>
            {
                await using var controller = open();
                await controller.StartAsync();
                await ShellStarter.BuiltInOnly.StartAsync(controller, new(id, Account: account.Id), (80, 24));
                message = controller.Message;
            });
            Check(host.Created.Count == 0 && message == ShellSelection.AccountRefusal(id), $"{id} never starts for an account");
        }

        var steps = new AgentShellRefusal { DefaultShell = "wsl" };
        Check(await new AgentStartFlow().StartShellAsync(steps.Profile.Id, steps) is null && !steps.Started &&
            steps.Message == ShellSelection.AccountRefusal("wsl"), "no account shell opens when only WSL could");
    }

    private static void CheckLayouts()
    {
        var ids = KnownShells.BuiltIn.Select(shell => shell.Id).Append("custom").Append("generic").ToArray();
        foreach (var id in ids)
        {
            Check(WindowRestorePlanner.NormalizeProfile(id) == id, $"a layout keeps {id}");
            Check(Plan(id).Single().ProfileId == id, $"a layout with {id} loads");
        }
        Check(WindowRestorePlanner.NormalizeProfile("zsh") == "generic" &&
            WindowRestorePlanner.NormalizeProfile("cmd+profile") == "generic", "other ids are saved as generic");
        try
        {
            Plan("zsh");
            throw new InvalidOperationException("A layout with an unknown id was planned.");
        }
        catch (InvalidDataException) { }

        static IReadOnlyList<WorkspacePaneRestore> Plan(string id)
        {
            var pane = new WorkspacePaneSnapshot(Guid.NewGuid(), id);
            var tab = new WorkspaceTabSnapshot(Guid.NewGuid(), pane.Id, pane);
            var snapshot = new WorkspaceSnapshot(new(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, null,
                    WorkspaceSnapshotKind.Automatic, WorkspaceSnapshot.CurrentSchemaVersion),
                [new(Guid.NewGuid(), WorkspaceWindowMode.Normal, "Carbon", tab.Id, [tab])]);
            return WorkspaceRestorePlanner.Plan(snapshot, WindowRestorePlanner.SnapshotProfiles,
                new HashSet<string> { "Carbon" }, null);
        }
    }

    private static void CheckPromptSuggestions()
    {
        var frame = new TerminalFrame(1, 20, 1, 9, 0, true, false, false, [new(0, 0, @"C:\temp>", 0, 0)], []);
        frame = frame with { CursorColumn = 8 };
        Check(TerminalFolders.Suggest("cmd", frame) == @"C:\temp" && TerminalFolders.Suggest("git-bash", frame) is null &&
            TerminalFolders.Suggest("wsl", frame) is null && TerminalFolders.Suggest("custom", frame) is null,
            "only PowerShell and cmd prompts suggest a folder");
    }

    private static void CheckPreferences(string folder)
    {
        var path = Path.Combine(folder, "old.json");
        File.WriteAllText(path, """{"Version":1,"Theme":"Carbon","Shell":"cmd","CommandsShortcut":null,"PaletteShortcut":null}""");
        var store = new DesktopPreferencesStore(path);
        var (old, message) = store.Read();
        Check(message is null && old is { Shell: "cmd", LoadShellProfile: false, CustomShell: null }, "an earlier settings file loads");

        var custom = new CustomShellSettings(Path.Combine(folder, "nu.exe"), ["--login", "two words"]);
        store.Update(current => current with { LoadShellProfile = true, CustomShell = custom, Shell = "custom" });
        var saved = store.Read().Preferences;
        Check(saved.LoadShellProfile && saved.Shell == "custom" && saved.CustomShell?.ExecutablePath == custom.ExecutablePath &&
            saved.CustomShell.Arguments.SequenceEqual(custom.Arguments), "the new settings are kept");
        Check(!new CustomShellSettings("nu.exe", []).IsValid() && !new CustomShellSettings(custom.ExecutablePath, ["a\nb"]).IsValid() &&
            CustomShellSettings.ReadArguments("-a\r\n\r\ntwo words").SequenceEqual(["-a", "two words"]), "argument list");

        store.Update(current => current with { Shell = "pwsh+profile" });
        Check(store.Read().Preferences.Shell == "pwsh", "a requested name saved by an earlier Desktop");
        store.Update(current => current with { Shell = "custom" });
        Check(!(custom with { Arguments = [new string('a', 2049)] }).IsValid(), "an argument that the host refuses");
        var before = File.ReadAllText(path);
        var tooLong = custom with { Arguments = [new string('ż', 1900), new string('ż', 1900)] };
        var failure = "";
        try { store.Update(current => current with { CustomShell = tooLong }); }
        catch (InvalidOperationException refused) { failure = refused.Message; }
        Check(tooLong.IsValid() && failure.Contains("too long") && File.ReadAllText(path) == before,
            "settings that could not be read again are not saved");

        var presenter = new SettingsPresenter(() => store);
        presenter.Load();
        var shown = presenter.Present(TerminalTheme.Carbon, "custom", null, "", "", ["cmd", "custom"], userProfileSupported: false);
        Check(shown is { Shell: "nu.exe", LoadShellProfile: true, ShellProfileUnsupported: true } &&
            shown.CustomShell == custom.ExecutablePath, "settings name the custom shell and an unsupporting host");
        Check(!presenter.Present(TerminalTheme.Carbon, null, null, "", "", [], userProfileSupported: false).ShellProfileUnsupported,
            "no host is not an unsupporting host");
        presenter.StageField(new SettingsTarget("sessions", "sessions.shellProfile"), false);
        Check(presenter.ApplyDraft() && !store.Read().Preferences.LoadShellProfile, "the option is applied");
    }

    private static async Task CheckRequestedNamesAsync(string folder)
    {
        foreach (var (hostShells, option, expected) in new[]
        {
            (NewHost, false, "cmd"), (NewHost, true, "cmd+profile"), (OldHost, true, "cmd")
        })
        {
            DesktopPreferencesStore.Open().Update(current => current with { LoadShellProfile = option });
            var host = new ScriptedHost(hostShells);
            await host.RunAsync(async open =>
            {
                await using var controller = open();
                await controller.StartAsync();
                Check(controller.Shells.All(shell => !shell.Contains('+')) &&
                    controller.SupportsUserProfile == (hostShells == NewHost), "the controller lists plain names");
                await controller.CreateAsync("cmd", (80, 24));
                await controller.CreateInFolderAsync("cmd", (80, 24), folder, null);
                await controller.CreateAgentShellAsync(Guid.NewGuid(), "cmd", null, (80, 24));
            });
            Check(host.Created.Count == 3 && host.Created.Take(2).All(request => request.Text == expected) &&
                host.Created[2] is { Op: "create.agent.shell", Text: "cmd" },
                $"every start without an account asks for {expected}: {string.Join(", ", host.Created.Select(request => $"{request.Op}={request.Text}"))}");
        }
        DesktopPreferencesStore.Open().Update(current => current with { LoadShellProfile = false });
    }

    private static async Task CheckMissingShellsAsync()
    {
        foreach (var (id, expected) in new[]
        {
            ("git-bash", "Git Bash is not available"), ("wsl", "WSL is not available"), ("custom", "custom shell is not set")
        })
        {
            var host = new ScriptedHost(["cmd", "cmd+profile"]);
            var message = "";
            WorkspaceSessionLink? link = null;
            await host.RunAsync(async open => link = await SavedProfileLauncher.StartAsync(Pane(id), "", null, host.Generation,
                () => true, new ScreenProfileRecovery(), text => message = text, open,
                starter: new ShellStarter(new CustomShellStart(() => null, (_, _, _, _) => Task.FromResult<CliLaunchInput?>(null),
                    RememberedApprovals.Open))));
            Check(link is null && host.Created.Count == 0 && message.Contains(expected), $"a missing {id} starts nothing: {message}");
        }
    }

    private static async Task CheckCustomShellAsync(string folder)
    {
        var executable = Path.Combine(folder, "myshell.exe");
        File.Copy(Environment.ProcessPath!, executable);
        var approvals = new RememberedApprovals(new CliApprovalStore(Path.Combine(folder, "approvals.json")));
        var settings = new CustomShellSettings(executable, ["--login", "two words"]);
        CustomShellSettings? current = settings;
        var reviews = new List<CliApprovalChange>();
        var confirm = true;
        var starter = new ShellStarter(new CustomShellStart(() => current,
            (_, comparison, _, chosen) =>
            {
                reviews.Add(comparison.Change);
                return Task.FromResult(confirm ? new CliLaunchInput(chosen, []) : null);
            }, () => approvals));

        var first = await StartAsync(new("custom", folder));
        Check(reviews is [CliApprovalChange.New] && first.Create is { Cli: { } cli } && cli.Executable == executable &&
            cli.ProviderId == KnownShells.Custom && cli.WorkingDirectory == folder && cli.Arguments.SequenceEqual(settings.Arguments), "a new file is reviewed first");
        var second = await StartAsync(new("custom"));
        Check(reviews.Count == 1 && second.Create?.Cli?.WorkingDirectory ==
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "an approved file starts without a question");

        using (var file = new FileStream(executable, FileMode.Append)) file.WriteByte(0);
        confirm = false;
        var cancelled = await StartAsync(new("custom"));
        Check(cancelled.Create is null && reviews is [_, CliApprovalChange.Changed] &&
            cancelled.Message == "myshell.exe was not started.", "a cancelled review starts nothing");
        confirm = true;
        Check((await StartAsync(new("custom"))).Create is not null && reviews is [_, _, CliApprovalChange.Changed],
            "a cancelled review approves nothing");

        var account = await StartAsync(new("custom", Account: Guid.NewGuid()));
        Check(account.Create is null && reviews.Count == 3 && account.Message.Contains("not supported"),
            "no custom shell starts for an account");

        var refused = await StartAsync(new("custom", folder), OldHost);
        Check(refused.Create is null && reviews.Count == 3 && refused.Message.Contains("host does not support"),
            "an older host is named before any review");

        // A saved pane starts through the same path and keeps only the id.
        var host = new ScriptedHost(NewHost);
        WorkspaceSessionLink? link = null;
        await host.RunAsync(async open => link = await SavedProfileLauncher.StartAsync(Pane("custom"), folder, null,
            host.Generation, () => true, new ScreenProfileRecovery(), _ => { }, open, starter: starter));
        Check(link is not null && host.Created.Single().Cli?.Executable == executable, "a saved custom pane starts the chosen file");

        File.Delete(executable);
        var missing = await StartAsync(new("custom"));
        Check(missing.Create is null && missing.Message.Contains("myshell.exe is missing"), "a missing file is explained");
        current = null;
        Check((await StartAsync(new("custom"))).Message.Contains("not set"), "an unset custom shell is explained");

        var steps = new AgentShellRefusal();
        Check(await new AgentStartFlow().StartShellAsync(steps.Profile.Id, steps) is null && !steps.Started &&
            steps.Message.Contains("not supported for the custom shell"), "an account shell is not opened on a custom default");

        async Task<(Request? Create, string Message)> StartAsync(ShellStart start, string[]? shells = null)
        {
            var owner = new ScriptedHost(shells ?? NewHost);
            var message = "";
            await owner.RunAsync(async open =>
            {
                await using var controller = open();
                await controller.StartAsync();
                await starter.StartAsync(controller, start, (80, 24));
                message = controller.Message;
            });
            return (owner.Created.SingleOrDefault(), message);
        }
    }

    private static WorkspacePaneSnapshot Pane(string profile) =>
        new(Guid.NewGuid(), profile, Session: new(Guid.NewGuid(), Guid.NewGuid()));

    private static void Check(bool success, string reason)
    {
        if (!success) throw new InvalidOperationException(reason);
    }

    /// <summary>Answers the few calls a start makes, over private pipes.</summary>
    private sealed class ScriptedHost(string[] shells)
    {
        internal Guid Generation { get; } = Guid.NewGuid();
        internal List<Request> Created { get; } = [];

        internal async Task RunAsync(Func<Func<SessionController>, Task> use)
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var client = Guid.NewGuid();
            var names = (Control: $"al-shells-{Guid.NewGuid():N}", Data: $"al-shells-{Guid.NewGuid():N}");
            using var control = Server(names.Control);
            using var data = Server(names.Data);
            var connected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            async Task<Connection> OpenAsync(CancellationToken ct)
            {
                var controlPipe = await ConnectAsync(control, names.Control, ct);
                var dataPipe = await ConnectAsync(data, names.Data, ct);
                connected.TrySetResult();
                return new Connection(new SessionClient(new(controlPipe, default), new(dataPipe, default),
                    new Reply(Guid.NewGuid(), Generation, client)));
            }

            var host = Task.Run(async () =>
            {
                await connected.Task.WaitAsync(limit.Token);
                var sessions = new List<SessionInfo>();
                try
                {
                    while (true)
                    {
                        var request = await Wire.ReadRequestAsync(control, limit.Token);
                        var reply = new Reply(request.RequestId, Generation, client);
                        if (request.Op.StartsWith("create", StringComparison.Ordinal))
                        {
                            Created.Add(request);
                            sessions.Add(new(Guid.NewGuid(), "cmd", 1, 1, 1, false, false));
                        }
                        await Wire.SendAsync(control, request.Op switch
                        {
                            "shells" => reply with { Shells = shells },
                            "list" => reply with { Sessions = [.. sessions] },
                            "agent.capabilities" => reply with { AgentVersion = 1 },
                            "cli.capabilities" => reply with { CliVersion = 1 },
                            "detach" => reply,
                            _ when request.Op.StartsWith("create", StringComparison.Ordinal) => reply with { Info = sessions[^1] },
                            _ => reply with { Error = SessionErrorCodes.UnknownOp }
                        }, limit.Token);
                    }
                }
                catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException) { }
            }, limit.Token);

            await use(() => new SessionController(new SessionConnection(OpenAsync))).WaitAsync(limit.Token);
            limit.Cancel();
            try { await host; }
            catch (OperationCanceledException) { }
        }

        private static NamedPipeServerStream Server(string name) => new(name, PipeDirection.InOut, 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

        private static async Task<NamedPipeClientStream> ConnectAsync(NamedPipeServerStream server, string name,
            CancellationToken ct)
        {
            var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
            await Task.WhenAll(server.WaitForConnectionAsync(ct), pipe.ConnectAsync(ct));
            return pipe;
        }
    }

    private sealed class AgentShellRefusal : IAgentStartSteps
    {
        internal AgentProfile Profile { get; } = new(Guid.NewGuid(), "Work", "claude",
            new ConfigDirectoryAccount(Path.GetTempPath()));
        internal bool Started { get; private set; }
        internal string Message { get; private set; } = "";
        public bool Current => true;
        public void Say(string message) => Message = message;
        public Task<AgentProfile?> FindProfileAsync(Guid id) => Task.FromResult<AgentProfile?>(Profile);
        public Task<bool> SupportsAgentsAsync() => Task.FromResult(true);
        public string? DefaultShell { get; init; } = "custom";
        public Task<string?> KnownFolderAsync() => Task.FromResult<string?>(null);
        public Task<IReadOnlyList<SessionProfile>?> ReadSessionProfilesAsync() =>
            Task.FromResult<IReadOnlyList<SessionProfile>?>([]);
        public Task<bool> ConfirmSharedLoginAsync(IAgentAdapter adapter) => Task.FromResult(true);
        public Task<SessionInfo?> StartShellAsync(Guid profileId, string shell, string? folder)
        {
            Started = true;
            return Task.FromResult<SessionInfo?>(null);
        }

        public Task<CliCandidate?> FindExecutableAsync(IAgentAdapter adapter) => throw new NotSupportedException();
        public Task<CliCandidate?> ChooseExecutableAsync(IAgentAdapter adapter, string? unusable) =>
            throw new NotSupportedException();
        public Task ReplaceRememberedAsync(string unusable, CliApprovalSnapshot approved) => throw new NotSupportedException();
        public Task<CliApprovalSnapshot?> PrepareAsync(CliCandidate candidate) => throw new NotSupportedException();
        public Task<CliApprovalChange> CompareAsync(CliApprovalSnapshot snapshot) => throw new NotSupportedException();
        public Task<string?> ReviewAsync(CliApprovalSnapshot snapshot, string folder) => throw new NotSupportedException();
        public Task<CliApproval?> ApproveAsync(CliApprovalSnapshot snapshot) => throw new NotSupportedException();
        public Task<AgentLoginSettings> ReadProjectSettingsAsync(IAgentAdapter adapter, string folder) =>
            throw new NotSupportedException();
        public Task<bool> ConfirmProjectSettingsAsync(IAgentAdapter adapter, AgentLoginSettings found) =>
            throw new NotSupportedException();
        public Task<bool> ChoseFolderBeforeAsync(string folder) => throw new NotSupportedException();
        public Task<string?> ChooseFolderAsync(IAgentAdapter adapter, string? suggested = null) =>
            throw new NotSupportedException();
        public Task<SessionInfo?> StartAsync(AgentLaunch launch, CliApproval approval, string folder) =>
            throw new NotSupportedException();
    }
}
