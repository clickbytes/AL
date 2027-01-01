using AL.Agents;
using AL.Desktop;
using AL.Discovery;
using AL.Session.Contracts;
using static AgentStartStandIns;

/// <summary>What the start flow decides between the approval, the program, the folder, the login and the start.</summary>
internal static class AgentStartDecisionChecks
{
    internal static async Task CheckApprovalStatesAsync(Files files)
    {
        var steps = files.Steps("claude");
        steps.Change = CliApprovalChange.Unchanged;
        Expect(await Start(steps) is not null && !steps.Log.Contains("review") && steps.Starts == 1 &&
            steps.Message == $"Started Claude Code · Work in {files.Folder}", "An unchanged approval: " + steps.Message);
        foreach (var change in new[] { CliApprovalChange.New, CliApprovalChange.Changed })
        {
            steps = files.Steps("claude");
            steps.Change = change;
            Expect(await Start(steps) is not null && steps.Log.IndexOf("review") < steps.Log.IndexOf("approve") &&
                steps.Starts == 1, "A new or changed file needs a review first.");
            steps = files.Steps("claude");
            (steps.Change, steps.Reviewed) = (change, null);
            Expect(await Start(steps) is null && !steps.Log.Contains("approve") && steps.Starts == 0 &&
                steps.Message == "Agent launch cancelled.", "A cancelled review must start nothing.");
        }
        steps = files.Steps("claude");
        steps.Approved = false;
        Expect(await Start(steps) is null && steps.Starts == 0, "Nothing starts without an approval.");
    }

    internal static async Task CheckExecutableAsync(Files files)
    {
        var steps = files.Steps("claude");
        steps.OnPath = false;
        Expect(await Start(steps) is null && steps.Log.Contains("choose") && steps.Starts == 0 &&
            steps.Message.Contains("was not found"), "No executable and no choice.");
        steps = files.Steps("claude");
        (steps.OnPath, steps.Chosen) = (false, files.Executable("codex"));
        Expect(await Start(steps) is null && !steps.Log.Contains("prepare") && steps.Message.Contains("claude.exe"),
            "A file of another tool must be refused.");
        steps = files.Steps("claude");
        (steps.OnPath, steps.Chosen) = (false, files.Executable("claude"));
        Expect(await Start(steps) is not null && steps.Prepared?.ProviderId == "claude", "A chosen file of the agent.");

        var path = Path.GetDirectoryName(files.Executable("claude").FullPath)!;
        Expect(AgentExecutables.Find(Adapter("claude"), [path], [".EXE"]) is { Source: CliSource.Path, ProviderId: "claude" } &&
            AgentExecutables.Find(Adapter("codex"), [path], [".EXE"])?.ProviderId == "codex" &&
            AgentExecutables.Find(Adapter("claude"), [files.Folder], [".EXE"]) is null, "PATH lookup.");

        steps = files.Steps("claude");
        (steps.Known, steps.Picked) = (null, null);
        Expect(await Start(steps) is null && steps.Log.Contains("folder") && !steps.Log.Contains("prepare") &&
            steps.Message.Contains("No working folder"), "Without a folder the user is asked.");
        steps = files.Steps("claude");
        steps.Known = null;
        Expect(await Start(steps) is not null && steps.StartedIn == files.Folder, "A picked folder.");
        steps = files.Steps("claude");
        steps.ChosenBefore = false;
        steps.Known = Directory.CreateDirectory(Path.Combine(files.Folder, "forged")).FullName;
        Expect(await Start(steps) is not null && steps.Suggested == steps.Known && steps.StartedIn == files.Folder,
            "A folder that the user never chose is only suggested.");
        steps = files.Steps("claude");
        var recorded = Directory.CreateDirectory(Path.Combine(files.Folder, "recorded")).FullName;
        (steps.ChosenBefore, steps.LastRun) = (false, recorded);
        Expect(await Start(steps) is not null && !steps.Log.Contains("folder") && steps.StartedIn == recorded,
            "Without a chosen current folder the last run of the account gives the folder.");
        steps = files.Steps("claude");
        steps.LastRun = recorded;
        Expect(await Start(steps) is not null && !steps.Log.Contains("last") && steps.StartedIn == files.Folder,
            "A chosen current folder comes before the last run.");
        steps = files.Steps("claude");
        (steps.ChosenBefore, steps.LastRun) = (false, recorded);
        Expect(await Start(steps, new(steps.Profile!.Id, AgentStartMode.Resume, "id")) is not null &&
            !steps.Log.Contains("last") && steps.Log.Contains("folder"), "A named conversation takes no other folder.");
        steps = files.Steps("claude");
        Expect(await Start(steps) is not null && !steps.Log.Contains("folder"), "A folder chosen before needs no dialog.");
        steps = files.Steps("claude");
        var requested = Directory.CreateDirectory(Path.Combine(files.Folder, "requested")).FullName;
        Expect(await Start(steps, new(steps.Profile!.Id, AgentStartMode.Resume, "id", requested)) is not null &&
            !steps.Log.Contains("known") && steps.StartedIn == requested, "The requested folder wins.");
        steps = files.Steps("claude");
        Expect(await Start(steps, new(steps.Profile!.Id, AgentStartMode.Resume, "id", AskFolder: true)) is not null &&
            !steps.Log.Contains("known") && steps.Log.Contains("folder"),
            "A launch that asks does not take the current terminal's folder.");
        steps = files.Steps("claude");
        (steps.Known, steps.Picked) = (null, null);
        Expect(await Start(steps, new(steps.Profile!.Id, AgentStartMode.SignIn)) is not null &&
            !steps.Log.Contains("known") && !steps.Log.Contains("folder") &&
            steps.StartedIn == ((ConfigDirectoryAccount)steps.Profile!.Account).Directory, "Signing in asks for no folder.");
    }

    internal static async Task CheckRefusalsAsync(Files files)
    {
        async Task Refused(Action<Steps> arrange, string message, AgentLaunch? launch = null)
        {
            var steps = files.Steps("claude");
            var id = steps.Profile!.Id;
            arrange(steps);
            Expect(await Start(steps, launch ?? new(id)) is null && steps.Starts == 0 && steps.Message.Contains(message),
                $"Expected '{message}', got '{steps.Message}'.");
        }

        await Refused(steps => steps.Profile = null, "no longer exists");
        await Refused(steps => steps.Profile = steps.Profile! with { AdapterId = "other" }, "not supported");
        await Refused(steps => steps.Profile = steps.Profile! with
        {
            Account = new ConfigDirectoryAccount(Path.Combine(files.Folder, "missing"))
        }, "profile folder");
        await Refused(steps => steps.ProfileFailure = new InvalidDataException(), "could not be read");
        await Refused(_ => { }, "working folder is unavailable",
            new(files.Steps("claude").Profile!.Id, Folder: Path.Combine(files.Folder, "missing")));
    }

    internal static async Task CheckProjectSettingsAsync(Files files)
    {
        foreach (var found in new AgentLoginSettings[] { new(["apiKeyHelper"]), new([], Unreadable: true) })
        {
            var steps = files.Steps("claude");
            steps.Project = found;
            Expect(await Start(steps) is not null && steps.Log.IndexOf("project") < steps.Log.IndexOf("override") &&
                steps.Log.IndexOf("override") < steps.Log.IndexOf("approve") && steps.Remembered == found,
                "A project that may replace the login is confirmed, and the answer is kept.");
            steps = files.Steps("claude");
            (steps.Project, steps.Accepted) = (found, true);
            Expect(await Start(steps) is not null && !steps.Log.Contains("override"),
                "Accepted findings are not asked about again.");
            steps = files.Steps("claude");
            (steps.Project, steps.Proceed) = (found, false);
            Expect(await Start(steps) is null && steps.Starts == 0 && steps.Message == "Launch cancelled." &&
                steps.Remembered is null, "A declined project warning starts nothing.");
            steps = files.Steps("claude");
            steps.Project = found;
            Expect(await Start(steps, new(steps.Profile!.Id, AgentStartMode.SignIn)) is not null &&
                !steps.Log.Contains("override"), "Signing in uses no project.");
        }
        var harmless = files.Steps("claude");
        Expect(await Start(harmless) is not null && !harmless.Log.Contains("override") && harmless.Remembered is not null,
            "A harmless project needs no question and forgets earlier findings.");

        var store = new AcceptedProjectSettings(Path.Combine(files.Folder, "accepted.json"));
        var named = new AgentLoginSettings(["b", "a"]);
        store.Remember("claude", files.Folder, named);
        Expect(store.Covers("claude", files.Folder.ToUpperInvariant() + "\\", new(["a", "b"])) &&
            !store.Covers("codex", files.Folder, named) && !store.Covers("claude", files.Folder, new(["a", "b", "c"])) &&
            !store.Covers("claude", files.Folder, named with { Unreadable = true }),
            "Only the same findings of the same agent and folder are covered.");
        store.Remember("claude", files.Folder, new([]));
        Expect(!store.Covers("claude", files.Folder, named), "A clean result forgets the folder.");
    }

    internal static async Task CheckSharedLoginAsync(Files files)
    {
        Steps Live(string adapter, bool sameProfile = true)
        {
            var steps = files.Steps(adapter);
            steps.Live = [new(Guid.NewGuid(), sameProfile ? steps.Profile!.Id : Guid.NewGuid())];
            return steps;
        }

        var steps = Live("codex");
        Expect(await Start(steps) is not null && steps.Log.IndexOf("live") < steps.Log.IndexOf("confirm") &&
            steps.Log.IndexOf("confirm") < steps.Log.IndexOf("approve"), "A second process needs a confirmation.");
        steps = Live("codex");
        steps.Proceed = false;
        Expect(await Start(steps) is null && steps.Starts == 0, "A declined warning starts nothing.");
        steps = Live("codex", sameProfile: false);
        Expect(await Start(steps) is not null && !steps.Log.Contains("confirm"), "Another account needs no warning.");
        steps = Live("claude");
        Expect(await Start(steps) is not null && !steps.Log.Contains("live") && !steps.Log.Contains("confirm"),
            "A shareable login needs no warning.");
        steps = Live("codex");
        steps.Live = null;
        Expect(await Start(steps) is null && steps.Starts == 0, "An unanswered host question starts nothing.");
    }

    internal static async Task CheckRepeatedAndStaleAsync(Files files)
    {
        var flow = new AgentStartFlow();
        var steps = files.Steps("claude");
        var held = new TaskCompletionSource();
        steps.Hold = held.Task;
        var first = flow.StartAgentAsync(new(steps.Profile!.Id), steps);
        var second = flow.StartAgentAsync(new(steps.Profile.Id), steps);
        Expect(await second is null && flow.Busy, "A repeated click must not start another session.");
        held.SetResult();
        Expect(await first is not null && steps.Starts == 1 && !flow.Busy, "The first click starts one session.");

        // The window closes while each call or dialog is open. Nothing may follow that call.
        var complete = files.Steps("codex");
        (complete.OnPath, complete.Known, complete.Change) = (false, null, CliApprovalChange.New);
        complete.Chosen = files.Executable("codex");
        complete.Project = new(["any"]);
        complete.Live = [new(Guid.NewGuid(), complete.Profile!.Id)];
        Expect(await Start(complete) is not null, "The full path through every dialog.");
        foreach (var closeAt in complete.Log.Where(call => call != "start"))
        {
            steps = files.Steps("codex");
            (steps.OnPath, steps.Known, steps.Change) = (false, null, CliApprovalChange.New);
            steps.Chosen = files.Executable("codex");
            steps.Project = new(["any"]);
            steps.Live = [new(Guid.NewGuid(), steps.Profile!.Id)];
            steps.CloseAt = closeAt;
            Expect(await Start(steps) is null && steps.Starts == 0 && steps.Log[^1] == closeAt && steps.Message == "",
                $"A closed window continued after '{closeAt}': {string.Join(' ', steps.Log)}");
        }
    }

    internal static async Task CheckShellAsync(Files files)
    {
        var steps = files.Steps("codex");
        Expect(await new AgentStartFlow().StartShellAsync(steps.Profile!.Id, steps) is not null &&
            steps.Message == $"Opened PowerShell 7 with Codex · Work in {files.Folder}" &&
            !steps.Log.Contains("approve") && !steps.Log.Contains("path"), "Shell with an account: " + steps.Message);
        foreach (var (adapter, asks) in new[] { ("codex", true), ("claude", false) })
        {
            steps = files.Steps(adapter);
            steps.Live = [new(Guid.NewGuid(), steps.Profile!.Id)];
            steps.Proceed = false;
            Expect(await new AgentStartFlow().StartShellAsync(steps.Profile.Id, steps) is null == asks &&
                steps.Log.Contains("confirm") == asks && steps.Starts == (asks ? 0 : 1), "A shell on a login in use: " + adapter);
        }
    }

    private static Task<SessionInfo?> Start(Steps steps, AgentLaunch? launch = null) =>
        new AgentStartFlow().StartAgentAsync(launch ?? new(steps.Profile!.Id), steps);
}
