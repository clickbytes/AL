using AL.Session.Contracts;
using AL.Session.Transport;
using AL.SessionHost;
using AL.SessionHost.Tests;
using AL.Terminal;

internal sealed class EndedSessionChecks
{
    private readonly FakeProvider provider = new();
    private readonly SessionDirectory directory;
    private readonly Guid generation = Guid.NewGuid();
    private readonly Guid client = Guid.NewGuid();
    private readonly CancellationToken ct;

    private EndedSessionChecks(CancellationToken ct)
    {
        this.ct = ct;
        directory = new SessionDirectory(provider, sshExecutable: () => @"C:\fixture\ssh.exe");
    }

    internal static async Task RunAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await new EndedSessionChecks(limit.Token).ExitsAsync();
        await new EndedSessionChecks(limit.Token).OtherEndsAsync();
        await new EndedSessionChecks(limit.Token).OnlyTheLastAreKeptAsync();
        using var shellLimit = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        await new EndedSessionChecks(shellLimit.Token).KeepsWhatAProgramPrintedLastAsync();
        Console.WriteLine("PASS the host removes an ended terminal at once and remembers how it ended");
    }

    private async Task ExitsAsync()
    {
        var id = await StartAsync();
        Check(await ReadEndAsync(id) is null, "a running terminal has no end");
        End(3);
        await directory.ReapAsync();
        Check(directory.Empty && provider.Opened.Single().Disposals == 1, "removed at once");
        Check(await ReadEndAsync(id) is { Reason: SessionEndReason.Exited, ExitCode: 3, Shell: "ssh", Frame: not null },
            "the exit code and the last screen are kept");
        Check(await ReadEndAsync(id) is { ExitCode: 3 }, "and can be read again");

        id = await StartAsync();
        End(255);
        Check(await ReadEndAsync(id) is { ExitCode: 255 } && directory.Empty, "a question before the reaper is answered");
        Check(await ReadEndAsync(Guid.NewGuid()) is null, "an unknown terminal has no end");
    }

    private async Task OtherEndsAsync()
    {
        var request = New("create.ssh") with { Columns = 80, Rows = 24, Ssh = new("jumpbox") };
        var info = (await SendAsync(request)).Info!;
        Check((await SendAsync(New("close", info.Id) with { Epoch = info.Epoch })).Error is null, "close");
        Check(await ReadEndAsync(info.Id) is { Reason: SessionEndReason.Closed, ExitCode: null, Frame: null },
            "a closed terminal keeps no screen");

        var id = await StartAsync();
        await directory.ReapAsync(all: true);
        Check(await ReadEndAsync(id) is { Reason: SessionEndReason.Shutdown }, "a shutdown is told apart");
    }

    private async Task OnlyTheLastAreKeptAsync()
    {
        var ids = new List<Guid>();
        for (var i = 0; i < 33; i++)
        {
            ids.Add(await StartAsync());
            End(1);
            await directory.ReapAsync();
        }
        Check(await ReadEndAsync(ids[0]) is null && await ReadEndAsync(ids[1]) is not null &&
            await ReadEndAsync(ids[^1]) is not null, "the last 32 are kept");
    }

    // A real console delivers what a program printed just before its exit only while it closes. The window asks as soon
    // as the program has exited, and many runs make sure that a screen which was read too early would show here.
    private async Task KeepsWhatAProgramPrintedLastAsync()
    {
        const string marker = "AL-LAST-LINE";
        var terminals = new WindowsTerminalProvider();
        var command = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        // Every argument is quoted, so the switch travels with its command, and "rem" takes the closing quote.
        provider.RealSsh = (columns, rows, token) => terminals.StartCommandAsync(command,
            ["/d", $"/c echo {marker}& exit 3& rem"], Environment.SystemDirectory, columns, rows, token);
        for (var run = 0; run < 20; run++)
        {
            var id = await StartAsync();
            SessionEnd? end;
            while ((end = await ReadEndAsync(id)) is null) await Task.Delay(1, ct);
            var screen = string.Join('\n', (end.Frame?.Runs ?? []).GroupBy(text => text.Row)
                .Select(row => string.Concat(row.Select(text => text.Text))));
            Check(end.ExitCode == 3 && screen.Contains(marker, StringComparison.Ordinal),
                $"the last output of a real program is kept, run {run}: exit {end.ExitCode}, screen '{screen}'");
        }
    }

    private void End(int code)
    {
        var terminal = provider.Opened[^1];
        terminal.ExitCode = code;
        terminal.ProcessExited = true;
    }

    private async Task<Guid> StartAsync() =>
        (await SendAsync(New("create.ssh") with { Columns = 80, Rows = 24, Ssh = new("jumpbox") })).Info!.Id;

    private async Task<SessionEnd?> ReadEndAsync(Guid id)
    {
        var reply = await SendAsync(New("terminal.end", id));
        Check(reply is { Error: null, End: not null }, "terminal.end is answered");
        return reply.End!.End;
    }

    private Request New(string op, Guid id = default) => new(op, Guid.NewGuid(), generation, client, id);

    private Task<Reply> SendAsync(Request request) =>
        directory.HandleAsync(request, new(request.RequestId, generation, client), false, ct);

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
