using AL.Discovery;
using AL.Session.Client;
using AL.Session.Contracts;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;

namespace AL.Desktop;

internal static class CliLaunchProbe
{
    internal static Window Window(IClassicDesktopStyleApplicationLifetime lifetime, string path)
    {
        lifetime.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var window = new Window { Width = 260, Height = 120, ShowInTaskbar = false, ShowActivated = false };
        var exitCode = 1;
        window.Closed += (_, _) => lifetime.Shutdown(exitCode);
        window.Opened += async (_, _) =>
        {
            string report;
            try
            {
                report = await RunAsync();
                exitCode = 0;
            }
            catch (Exception failure) { report = $"FAIL {failure}"; }
            try
            {
                using var output = new StreamWriter(new FileStream(path, FileMode.CreateNew));
                await output.WriteLineAsync(report);
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) { exitCode = 1; }
            finally { window.Close(); }
        };
        return window;
    }

    private static async Task<string> RunAsync()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "TerminalFixture.exe");
        Require(Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var instance) &&
            instance != Guid.Empty && File.Exists(fixture) &&
            File.Exists(Path.Combine(AppContext.BaseDirectory, "AL.SessionProbe.exe")), "isolated lab bundle");
        var candidate = CliDiscovery.ManualCandidate("generic", fixture)
            ?? throw new InvalidOperationException("The bundled fixture was not discovered.");
        var snapshot = CliDiscovery.PrepareApproval(candidate, [], [])
            ?? throw new InvalidOperationException("Could not capture fixture identity.");
        var approval = CliDiscovery.Approve(snapshot, [], [])
            ?? throw new InvalidOperationException("The fixture identity changed.");

        var directory = Directory.CreateTempSubdirectory("al-cli-probe-cwd-");
        var marker = Path.Combine(directory.FullName, "cli-fixture-started.txt");
        var request = new CliLaunchRequest(approval.Candidate.ProviderId, approval.Candidate.FullPath,
            FromPath: false, null, null, approval.Identity.Size, approval.Identity.LastWriteUtc, approval.Identity.Sha256,
            ["cli-probe", "argument with spaces", "quote\"and\\", "", directory.FullName], directory.FullName);
        const string privateVariable = "AL_CLI_PROBE_PRIVATE";
        var previous = Environment.GetEnvironmentVariable(privateVariable);
        Environment.SetEnvironmentVariable(privateVariable, "synthetic-probe-value");
        using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        var token = budget.Token;
        try
        {
            await using var client = await SessionClient.OpenAsync(token);
            Require((await client.ListAsync(token)).Length == 0, "empty owner");
            try
            {
                var invalidHash = (request.Sha256[0] == '0' ? "1" : "0") + request.Sha256[1..];
                try
                {
                    await client.CreateCliAsync(request with { Sha256 = invalidHash }, 100, 25, null, token);
                    throw new InvalidOperationException("Host accepted a different executable fingerprint.");
                }
                catch (InvalidOperationException failure) when (failure.Message == "cli_approval_changed") { }
                Require(!File.Exists(marker) && (await client.ListAsync(token)).Length == 0,
                    "wrong fingerprint has no process or session effect");

                var session = await client.CreateCliAsync(request, 100, 25, null, token);
                Require(session is { Shell: "generic", CanWrite: true }, "approved CLI creates owned session");
                await WaitForAsync(client, session, "CLI PROBE argv=True cwd=True env=True cpu=500", token);
                await WaitForAsync(client, session, "FIXTURE READY token=B", token);
                Require(File.Exists(marker), "fixture received approved working directory");
                var resources = await client.ReadResourcesAsync(session.Id, token);
                Require(resources.LocalCpuBasisPoints is { State: ResourceReadingState.Known, Value: 500 } &&
                    resources.RequestedCpuBasisPoints is { State: ResourceReadingState.Known, Value: 500 },
                    "normal capped job applies to GenericCLI");
                await client.WriteAsync(session.Id, session.Epoch, "key GENERIC-CLI\r", token);
                await WaitForAsync(client, session, "KEY ACK GENERIC-CLI", token);
                return $"PASS fingerprint_rejected=true argv=true cwd=true env_filtered=true cpu=500 " +
                    $"pty_echo=true pid={session.ProcessId} clean=true";
            }
            finally
            {
                using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                foreach (var session in await client.ListAsync(cleanup.Token))
                    await client.CloseAsync(session.Id, session.Epoch, cleanup.Token);
                Require((await client.ListAsync(cleanup.Token)).Length == 0, "test client sessions closed");
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable(privateVariable, previous);
            File.Delete(marker);
            directory.Delete();
        }
    }

    private static async Task WaitForAsync(SessionClient client, SessionInfo session, string expected,
        CancellationToken token)
    {
        try
        {
            while (true)
            {
                var view = await client.ReadAsync(session.Id, -1, token);
                if (view.Frame?.Runs.GroupBy(run => run.Row).Any(row => string.Concat(row.OrderBy(run => run.Column)
                    .Select(run => run.Text)).Contains(expected, StringComparison.Ordinal)) == true) return;
                await Task.Delay(25, token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw new TimeoutException($"No fixture acknowledgement for {expected}.");
        }
    }

    private static void Require(bool condition, string checkpoint)
    {
        if (!condition) throw new InvalidOperationException(checkpoint);
    }
}
