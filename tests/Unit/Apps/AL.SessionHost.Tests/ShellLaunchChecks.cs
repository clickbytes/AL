using AL.Discovery;
using AL.Session.Contracts;
using AL.Session.Transport;

namespace AL.SessionHost.Tests;

/// <summary>Shell names, the user profile variants and the executable that the user chose.</summary>
internal static class ShellLaunchChecks
{
    internal static async Task RunAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        Check(CliDiscovery.CustomProviderId == KnownShells.Custom, "discovery and protocol name the custom provider alike");
        await CheckPlainNamesAsync(limit.Token);
        await CheckCustomAsync(limit.Token);
        await CheckCustomEnvironmentAsync(limit.Token);
        await CheckShellWithoutAccountsAsync(limit.Token);
        await CheckAccountInGitBashAsync(limit.Token);
        Console.WriteLine("PASS shell sessions report plain names; custom executables need their approved file");
    }

    private static async Task CheckPlainNamesAsync(CancellationToken ct)
    {
        var provider = new FakeProvider();
        using var fixture = new AgentFixture(provider);
        var profile = fixture.Profile("work", "claude");
        foreach (var request in (Request[])
        [
            fixture.New("create") with { Text = "fake+profile", Columns = 80, Rows = 24 },
            fixture.New("create.folder") with
            { Text = "fake+profile", WorkingDirectory = fixture.Root, Columns = 80, Rows = 24 }
        ])
        {
            var reply = await fixture.Send(request, ct);
            Check(reply.Error is null && reply.Info!.Shell == "fake" && provider.Shell == "fake+profile",
                $"{request.Op} passes the request on and reports the plain name: {reply.Error}");
        }
        var account = await fixture.Send(fixture.Shell(profile.Id, "fake+profile") with { WorkingDirectory = fixture.Root }, ct);
        Check(account.Error is null && account.Info!.Shell == "fake" && provider.Shell == "fake",
            $"an account shell never loads the user's startup files: {account.Error}");
        Check(provider.Context!.Environment["CLAUDE_CONFIG_DIR"] == AgentFixture.Folder(profile) &&
            provider.WorkingDirectory == fixture.Root, "an account shell keeps account and folder");
        await fixture.Sessions.ReapAsync(all: true);
        fixture.Passed();
    }

    private static async Task CheckCustomAsync(CancellationToken ct)
    {
        var provider = new FakeProvider();
        using var fixture = new AgentFixture(provider);
        var executable = Path.Combine(fixture.Root, "shell.exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), executable);
        var cli = AgentFixture.Approve(KnownShells.Custom, executable, fixture.Root);
        Request Launch(CliLaunchRequest request) => fixture.New("create.cli") with { Cli = request, Columns = 80, Rows = 24 };

        var started = await fixture.Send(Launch(cli), ct);
        Check(started.Error is null && started.Info!.Shell == KnownShells.Custom && provider.Executable == executable &&
            provider.CustomShell,
            $"an approved custom executable starts: {started.Error}");
        var fromPath = await fixture.Send(Launch(cli with { FromPath = true, PathIndex = 0, ExtensionIndex = 0 }), ct);
        Check(fromPath.Error == SessionErrorCodes.CliApprovalChanged, "a custom executable is never taken from PATH");
        var real = new SessionDirectory(new AL.Terminal.WindowsTerminalProvider());
        var named = fixture.New("create") with { Text = KnownShells.Custom, Columns = 80, Rows = 24 };
        var refused = await real.HandleAsync(named, new(named.RequestId, named.Generation, named.Client), false, ct);
        Check(refused.Error == SessionErrorCodes.UnsupportedShell, "custom is not a built-in shell");

        File.AppendAllText(executable, "changed");
        var changed = await fixture.Send(Launch(cli), ct);
        Check(changed.Error == SessionErrorCodes.CliApprovalChanged && provider.Opened.Count == 1,
            "a changed custom executable is refused");
        await fixture.Sessions.ReapAsync(all: true);
        fixture.Passed();
    }

    // A copy of cmd stands in for the chosen executable and writes down what it received.
    private static async Task CheckCustomEnvironmentAsync(CancellationToken ct)
    {
        const string marker = "AL_CUSTOM_MARKER";
        var previous = Environment.GetEnvironmentVariable(marker);
        using var fixture = new AgentFixture(new AL.Terminal.WindowsTerminalProvider());
        var executable = Path.Combine(fixture.Root, "shell.exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), executable);
        try
        {
            Environment.SetEnvironmentVariable(marker, "from-host");
            var custom = await ReadAsync(KnownShells.Custom);
            Check(custom["PATH"] == Environment.GetEnvironmentVariable("PATH") &&
                custom["USERPROFILE"] == Environment.GetEnvironmentVariable("USERPROFILE") &&
                custom[marker] == "from-host", "a custom shell has the environment of the host");
            var generic = await ReadAsync("generic");
            Check(!generic.ContainsKey("PATH") && !generic.ContainsKey("USERPROFILE") && !generic.ContainsKey(marker),
                "other CLI launches keep the minimal environment");
            fixture.Passed();
        }
        finally
        {
            await fixture.Sessions.ReapAsync(all: true);
            Environment.SetEnvironmentVariable(marker, previous);
        }

        async Task<Dictionary<string, string>> ReadAsync(string provider)
        {
            var cli = AgentFixture.Approve(provider, executable, fixture.Root) with { Arguments = ["/d"] };
            var started = await fixture.Send(fixture.New("create.cli") with { Cli = cli, Columns = 80, Rows = 24 }, ct);
            Check(started.Error is null, $"{provider} starts: {started.Error}");
            var session = started.Info!;
            var resources = (await fixture.Send(fixture.New("resources", session.Id), ct)).Resources!;
            Check(Unlimited(resources), $"{provider} runs without limits");
            var report = Path.Combine(fixture.Root, provider + ".env");
            var typed = await fixture.Send(fixture.New("write", session.Id, session.Epoch)
                with { Text = $"set>{provider}.partial & ren {provider}.partial {provider}.env\r" }, ct);
            Check(typed.Error is null, "typed command");
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
            wait.CancelAfter(TimeSpan.FromSeconds(20));
            while (!File.Exists(report)) await Task.Delay(50, wait.Token);
            var variables = AgentProbe.ReadReport(report).Select(line => line.Split('=', 2)).Where(part => part.Length == 2)
                .ToDictionary(part => part[0], part => part[1], StringComparer.OrdinalIgnoreCase);
            Check((await fixture.Send(fixture.New("close", session.Id, session.Epoch), ct)).Error is null, "close");
            return variables;
        }
    }

    // The unknown profile shows that the shell is refused before the account is bound.
    private static async Task CheckShellWithoutAccountsAsync(CancellationToken ct)
    {
        var provider = new FakeProvider();
        using var fixture = new AgentFixture(provider);
        var refused = await fixture.Send(fixture.Shell(Guid.NewGuid(), "wsl"), ct);
        var domains = await fixture.Send(fixture.New("domains"), ct);
        Check(refused.Error == SessionErrorCodes.UnsupportedShell && refused.Info is null && provider.Opened.Count == 0 &&
            domains.RootReservedSlots == 0, $"an account shell in WSL is refused: {refused.Error}");
        fixture.Passed();
    }

    // The probe reports what a CLI typed into the shell receives.
    private static async Task CheckAccountInGitBashAsync(CancellationToken ct)
    {
        var provider = new AL.Terminal.WindowsTerminalProvider();
        if (!provider.Available().Contains("git-bash"))
        {
            Console.WriteLine("SKIPPED account shell in Git Bash: it is not installed on this computer");
            return;
        }
        string[] changed = [AgentProbe.Switch, "ANTHROPIC_API_KEY", "CLAUDE_CONFIG_DIR", "HOME"];
        var previous = changed.Select(Environment.GetEnvironmentVariable).ToArray();
        using var fixture = new AgentFixture(provider);
        try
        {
            Environment.SetEnvironmentVariable(AgentProbe.Switch, "1");
            Environment.SetEnvironmentVariable("ANTHROPIC_API_KEY", "fixture-only");
            Environment.SetEnvironmentVariable("CLAUDE_CONFIG_DIR", null);
            // Keeps the shell's history file away from the person running the test.
            Environment.SetEnvironmentVariable("HOME", fixture.Root);
            var profile = fixture.Profile("bash", "claude");
            var opened = await fixture.Send(fixture.Shell(profile.Id, "git-bash") with { WorkingDirectory = fixture.Root }, ct);
            Check(opened.Error is null && opened.Info!.Shell == "git-bash", $"Git Bash account shell: {opened.Error}");
            var executable = Environment.ProcessPath!.Replace('\\', '/');
            var typed = await fixture.Send(fixture.New("write", opened.Info!.Id, opened.Info.Epoch)
                with { Text = $"'{executable}' typed\r" }, ct);
            Check(typed.Error is null, "typed command");

            var report = Path.Combine(AgentFixture.Folder(profile), AgentProbe.Report);
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
            wait.CancelAfter(TimeSpan.FromSeconds(20));
            while (!File.Exists(report)) await Task.Delay(50, wait.Token);
            var lines = AgentProbe.ReadReport(report);
            Check(lines.Contains("CLAUDE_CONFIG_DIR=" + AgentFixture.Folder(profile)) &&
                lines.Contains("ANTHROPIC_API_KEY=") && lines.Contains("ARGUMENTS=typed"),
                "a CLI typed into Git Bash uses that account");
            fixture.Passed();
        }
        finally
        {
            await fixture.Sessions.ReapAsync(all: true);
            for (var i = 0; i < changed.Length; i++) Environment.SetEnvironmentVariable(changed[i], previous[i]);
        }
    }

    /// <summary>The job of the terminal has no limit, and none was asked for.</summary>
    internal static bool Unlimited(TerminalResourceSnapshot resources) => ((ResourceReadingState[])
        [
            resources.RequestedCpuBasisPoints.State, resources.RequestedMemoryBytes.State,
            resources.RequestedProcesses.State, resources.LocalCpuBasisPoints.State,
            resources.LocalMemoryBytes.State, resources.LocalProcesses.State
        ]).All(state => state == ResourceReadingState.Unconfigured);

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
