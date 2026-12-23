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
            { Text = "fake+profile", WorkingDirectory = fixture.Root, Columns = 80, Rows = 24 },
            fixture.Shell(profile.Id, "fake+profile") with { WorkingDirectory = fixture.Root }
        ])
        {
            var reply = await fixture.Send(request, ct);
            Check(reply.Error is null && reply.Info!.Shell == "fake" && provider.Shell == "fake+profile",
                $"{request.Op} passes the request on and reports the plain name: {reply.Error}");
        }
        Check(provider.Context!.Environment["CLAUDE_CONFIG_DIR"] == AgentFixture.Folder(profile) &&
            provider.WorkingDirectory == fixture.Root, "an account shell with a user profile keeps account and folder");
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
        Check(started.Error is null && started.Info!.Shell == KnownShells.Custom && provider.Executable == executable,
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
            var lines = File.ReadAllLines(report);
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

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
