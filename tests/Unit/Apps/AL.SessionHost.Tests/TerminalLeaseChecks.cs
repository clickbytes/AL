using AL.Session.Contracts;
using AL.Session.Transport;
using static AL.SessionHost.Tests.DirectoryFixture;

namespace AL.SessionHost.Tests;

/// <summary>One directory through its life: each step reads what the steps before it left.</summary>
internal static class TerminalLeaseChecks
{
    internal static async Task RunAsync()
    {
        using var fixture = new DirectoryFixture();
        var (a, b, ct) = (fixture.A, fixture.B, fixture.Token);
        var (provider, directory) = (fixture.Provider, fixture.Directory);
        Task<Reply> Send(Request r, CancellationToken token = default) => fixture.Send(r, token);
        Request New(string op, Guid client, Guid id = default, long epoch = 0) => fixture.New(op, client, id, epoch);
        Request Create(string shell = "fake") => fixture.Create(shell);

        Check((await Send(Create("unknown"))).Error == "unsupported_shell");
        Check((await Send(Create("missing"))).Error == "shell_unavailable");
        Check((await Send(Create("start-fails"))).Error == "shell_start_failed");
        Check((await Send(New("create.cli", a) with { Columns = 80, Rows = 24 })).Error == "invalid_cli_launch");
        var corruptLaunch = new AL.Session.Contracts.CliLaunchRequest("generic", @"C:\test\dummy.exe",
            false, null, null, 1024, DateTime.UnixEpoch, new string('A', 64), ["x\0y"], @"C:\test");
        Check((await Send(New("create.cli", a) with { Cli = corruptLaunch, Columns = 80, Rows = 24 })).Error == "invalid_cli_launch");
        Check((await Send(Create() with { Cli = corruptLaunch })).Error == "unexpected_cli");

        Check((await Send(Create() with { Rows = 101 })).Error == "invalid_size");
        Check((await Send(Create() with { Columns = 0 })).Error == "invalid_size");
        Check(provider.Opened.Count == 0);
        var first = (await Send(Create())).Info!;
        var second = (await Send(Create())).Info!;
        var one = provider.Opened[0];
        var two = provider.Opened[1];
        Console.WriteLine("PASS invalid shell and size rejected without consuming slots");

        var readResources = New("resources", a, first.Id);
        var setCpu = New("resources.limits", a, first.Id, first.Epoch) with { Limits = TerminalJobLimits.Economical with { CpuBasisPoints = 350 } };
        Check((await Send(readResources)).Resources?.LocalCpuBasisPoints.Value == 500);
        Check((await Send(readResources with { Client = b })).Error == "not_attached");
        Check((await Send(setCpu with { Limits = new(4001, null, null) })).Error == "invalid_limits");
        Check((await Send(setCpu with { Text = "350" })).Error == "invalid_limits");
        Check((await Send(setCpu with { Epoch = first.Epoch + 1 })).Error == "stale_epoch");
        Check((await Send(setCpu)).Resources?.LocalCpuBasisPoints.Value == 350);
        await Send(New("attach", b, first.Id));
        Check((await Send(readResources with { Client = b })).Resources?.LocalCpuBasisPoints.Value == 350);
        Check((await Send(setCpu with { Client = b })).Error == "observer");
        Check((await Send(setCpu with { Limits = TerminalJobLimits.Economical })).Resources?.RequestedCpuBasisPoints.Value == 500);
        Console.WriteLine("PASS resource telemetry membership, write lease, cap boundary and readback");


        await Send(New("attach", b, first.Id));
        var wait = Send(New("read", b, first.Id) with { After = 0 });
        await one.Waiting.Task.WaitAsync(ct);
        Check((await Send(New("detach", b, first.Id))).Error is null);
        Check((await wait.WaitAsync(ct)).Error == "not_attached");
        Check(!one.Feed.Task.IsCompleted);
        one.Feed.SetResult();
        Console.WriteLine("PASS waiting reader cannot prevent detach or observe a later frame");

        await Send(New("attach", b, first.Id));
        var blocked = Send(New("write", a, first.Id, first.Epoch) with { Text = "block" });
        await one.Blocked.Task.WaitAsync(ct);
        var take = Send(New("take", b, first.Id, first.Epoch));
        Check(!take.IsCompleted);
        Check((await Send(New("write", a, second.Id, second.Epoch) with { Text = "ready" })).Error is null);
        Check(two.Effects == 1 && !blocked.IsCompleted);
        Check((await blocked.WaitAsync(ct)).Error == "input_outcome_unknown");
        var writer = (await take).Info!;
        Check(writer.CanWrite && writer.Epoch == 2 && one.Effects == 0);
        Check((await Send(New("write", a, first.Id, 1) with { Text = "old" })).Error == "stale_epoch");
        Check(one.Effects == 0);
        Console.WriteLine("PASS blocked write times out, independent session keeps working, stale effect denied");

        await Send(New("attach", b, second.Id));
        var losing = Send(New("read", a, second.Id) with { After = 0 });
        var gaining = Send(New("read", b, second.Id) with { After = 0 });
        await two.Waiting.Task.WaitAsync(ct);
        Check((await Send(New("take", b, second.Id, second.Epoch))).Info is { CanWrite: true, Epoch: 2 });
        var readers = await Task.WhenAll(losing, gaining).WaitAsync(ct);
        Check(readers[0].Info is { CanWrite: false, Epoch: 2 } && readers[1].Info is { CanWrite: true, Epoch: 2 });
        Check(!two.Feed.Task.IsCompleted && readers.All(r => r.Frame is null));
        Console.WriteLine("PASS silent PTY wakes both readers on takeover without a new frame");

        Check((await Send(New("claim", a, first.Id, 2))).Info is { CanWrite: false, Epoch: 2 });
        Check((await Send(New("detach", b, first.Id))).Error is null);
        Check((await Send(New("claim", b, first.Id, 3))).Error == "not_attached");
        Check((await Send(New("claim", a, first.Id, 2))).Error == "stale_epoch");
        Check((await Send(New("claim", a, first.Id, 3))).Info is { CanWrite: true, Epoch: 4 });
        Check((await Send(New("claim", a, first.Id, 4))).Info is { CanWrite: true, Epoch: 4 });
        await Send(New("attach", b, first.Id));
        Console.WriteLine("PASS conditional claim requires membership, current epoch and vacant writer");
        await Send(New("detach", a, first.Id));
        await Send(New("attach", a, first.Id));
        var attempts = await Task.WhenAll(new[] { a, b }.Select(client =>
            Task.Run(() => Send(New("claim", client, first.Id, 5)), ct)));
        Check(attempts.Count(r => r.Info is { CanWrite: true, Epoch: 6 }) == 1 &&
              attempts.Count(r => r.Error == "stale_epoch") == 1);
        Console.WriteLine("PASS two clients claiming a free terminal get one writer");

        one.DrainFailed = true;
        Check((await Send(New("read", b, first.Id))).Error == "session_closed");
        Check(one.Disposals == 1 && two.Disposals == 0);
        two.DrainFailed = true;
        await directory.ReapAsync();
        Check(two.Disposals == 1 && directory.Empty);
        Console.WriteLine("PASS read failure and reaper release both failed sessions exactly once");

        for (int i = 0; i < 32; i++) Check((await Send(Create())).Info is not null);
        Check((await Send(Create())).Error == "session_limit");
        Check(provider.Opened.Count == 34);
        await directory.ReapAsync(all: true);
        Check(directory.Empty && provider.Opened.All(p => p.Disposals == 1));
        Console.WriteLine("PASS all 32 slots reused and 33rd create denied");
    }
}
