using AL.Session.Contracts;
using AL.Session.Transport;
using AL.SessionHost;
using AL.SessionHost.Tests;

internal static class ExecutableGuardChecks
{
    internal static async Task RunAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var folder = Directory.CreateTempSubdirectory("al-exe-guard-");
        try
        {
            await RunAsync(folder.FullName, limit.Token);
        }
        catch
        {
            Console.WriteLine($"Executable guard fixture kept at {folder.FullName}");
            throw;
        }
        folder.Delete(recursive: true);
        Console.WriteLine("PASS an approved executable cannot be written, renamed or replaced until its process has started");
    }

    private static async Task RunAsync(string root, CancellationToken ct)
    {
        var tools = Directory.CreateDirectory(Path.Combine(root, "tools")).FullName;
        var executable = Path.Combine(tools, "tool.exe");
        var other = Path.Combine(tools, "other.exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), executable);
        File.Copy(executable, other);
        var launch = AgentFixture.Approve("custom", executable, root);

        (string Name, Action Change)[] changes =
        [
            // Shares everything itself, so that only the guard can refuse it.
            ("write", () => new FileStream(executable, FileMode.Open, FileAccess.Write,
                FileShare.ReadWrite | FileShare.Delete).Dispose()),
            ("delete", () => File.Delete(executable)),
            ("rename", () => File.Move(executable, executable + ".moved")),
            ("overwrite by a move", () => File.Move(other, executable, overwrite: true)),
            ("replace", () => File.Replace(other, executable, null)),
            ("rename of its folder", () => Directory.Move(tools, tools + "-moved"))
        ];

        var provider = new FakeProvider();
        var directory = new SessionDirectory(provider);
        string[]? accepted = null;
        provider.BeforeStart = _ =>
        {
            // Checked after the reply: a failure here would only look like a failed start.
            accepted = changes.Where(item => !Refused(item.Change)).Select(item => item.Name).ToArray();
            return Task.CompletedTask;
        };
        var request = new Request("create.cli", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Cli: launch, Columns: 80, Rows: 24);
        var reply = await directory.HandleAsync(request, new(request.RequestId, request.Generation, request.Client), false, ct);
        Check(accepted is { Length: 0 }, $"accepted while the process starts: {string.Join(", ", accepted ?? ["no start"])}");
        Check(reply.Error is null, $"the approved file starts: {reply.Error}");
        await directory.ReapAsync(all: true);

        using (var guard = CliLaunchPolicy.OpenApprovedExecutable(launch))
        {
            Check(guard is not null, "still approved");
            foreach (var (name, change) in changes) Check(Refused(change), $"{name} while the guard is open");
        }
        Check(!Refused(changes[0].Change), "write afterwards");
        File.Move(executable, executable + ".moved");
        File.Move(other, executable);
        Directory.Move(tools, tools + "-moved");
        Directory.Move(tools + "-moved", tools);
    }

    private static bool Refused(Action change)
    {
        try { change(); }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) { return true; }
        return false;
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
