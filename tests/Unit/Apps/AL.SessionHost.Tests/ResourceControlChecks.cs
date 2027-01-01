using AL.Extensions;
using AL.Session.Contracts;
using AL.Session.Transport;
using AL.SessionHost;
using AL.SessionHost.Tests;

internal static class ResourceControlChecks
{
    internal static async Task RunAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var ct = limit.Token;
        var generation = Guid.NewGuid();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var provider = new FakeProvider();
        var directory = new SessionDirectory(provider);
        Request New(string op, Guid client, Guid id = default, long epoch = 0) =>
            new(op, Guid.NewGuid(), generation, client, id, epoch);
        Task<Reply> Send(Request r) =>
            directory.HandleAsync(r, new(r.RequestId, generation, r.Client), false, ct);

        var created = await Send(New("create", a) with { Text = "fake", Columns = 80, Rows = 24 });
        var id = created.Info!.Id;
        var terminal = provider.Opened.Single();
        Task<Reply> Set(Guid client, TerminalJobLimits value, long epoch = 1) =>
            Send(New("resources.limits", client, id, epoch) with { Limits = value });
        Task<Reply> Cpu(Guid client, int value, long epoch = 1) => Set(client, new(value, null, null), epoch);
        Task<Reply> Slots(Guid client, long epoch, string count = "2") =>
            Send(New("domains.limit", client, id, epoch) with { Text = count, Domain = "local" });

        Check((await Send(New("resources", b, id))).Error == "not_attached");
        Check((await Cpu(b, 100)).Error == "not_attached");
        Check((await Send(New("attach", b, id))).Info is { CanWrite: false });
        Check((await Send(New("resources", b, id))).Resources?.LocalCpuBasisPoints.Value == 500);
        Check((await Cpu(b, 100)).Error == "observer");
        Check((await Slots(b, 1)).Error == "observer");
        Check((await Cpu(a, 100, 2)).Error == "stale_epoch");
        foreach (var value in new TerminalJobLimits[] { new(0, null, null), new(4001, null, null), new(-1, null, null),
            new(null, TerminalJobLimits.MinMemoryBytes - 1, null), new(null, null, 0) })
            Check((await Set(a, value)).Error == "invalid_limits");
        Check((await Send(New("resources.limits", a, id, 1))).Error == "invalid_limits");
        Check((await Send(New("resources", a, id) with { Limits = TerminalJobLimits.None })).Error == "invalid_limits");
        Check(terminal.CpuWrites == 0);
        // A package that declares less is refused, so that no job gets a limit that could not be changed.
        Check(ExtensionManifestReader.MinimumMemoryBytes == (long)TerminalJobLimits.MinMemoryBytes);

        var holder = Send(New("write", a, id, 1) with { Text = "hold" });
        await terminal.Blocked.Task.WaitAsync(ct);
        var take = Send(New("take", b, id, 1));
        var queued = Cpu(a, 150);
        var queuedSlots = Slots(a, 1);
        Check(!take.IsCompleted && !queued.IsCompleted && !queuedSlots.IsCompleted);
        terminal.Feed.SetResult();
        Check((await holder).Error is null && (await take).Info is { CanWrite: true, Epoch: 2 });
        Check((await queued).Error == "stale_epoch" && (await queuedSlots).Error == "stale_epoch");
        Check(terminal.CpuWrites == 0);
        // A package that declares less is refused, so that no job gets a limit that could not be changed.
        Check(ExtensionManifestReader.MinimumMemoryBytes == (long)TerminalJobLimits.MinMemoryBytes);
        Check((await Cpu(b, 1, 2)).Resources?.LocalCpuBasisPoints.Value == 1);
        Check((await Cpu(b, 500, 2)).Resources?.LocalCpuBasisPoints.Value == 500);
        terminal.CpuCeiling = 4000;
        var sibling = (await Send(New("create", a) with { Text = "fake", Columns = 80, Rows = 24 })).Info!;
        // A limit is a cap and reserves nothing, so two terminals can both have the largest one.
        Check((await Cpu(b, 4000, 2)).Resources?.LocalCpuBasisPoints.Value == 4000);
        var other = await Send(New("resources.limits", a, sibling.Id, sibling.Epoch) with { Limits = new(4000, null, null) });
        Check(other.Resources?.LocalCpuBasisPoints.Value == 4000);
        Check((await Cpu(b, 1500, 2)).Resources?.LocalCpuBasisPoints.Value == 1500);
        terminal.RefuseCpu = true;
        Check((await Cpu(b, 3500, 2)).Error == "limits_unavailable");
        terminal.RefuseCpu = false;
        Check((await Slots(b, 2, "1")).Error == "domain_limit_in_use");
        Check((await Cpu(b, 500, 2)).Resources?.LocalCpuBasisPoints.Value == 500);
        Check((await Slots(b, 2)).Error is null);
        Check((await Send(New("close", a, sibling.Id, sibling.Epoch))).Error is null);
        terminal.CpuCeiling = 250;
        Check((await Cpu(b, 251, 2)).Error == "limits_unavailable");
        Check((await Cpu(b, 250, 2)).Resources?.RequestedCpuBasisPoints.Value == 250);
        terminal.RefuseCpu = true;
        Check((await Cpu(b, 100, 2)).Error == "limits_unavailable");
        Check((await Send(New("resources", a, id))).Resources?.LocalCpuBasisPoints.Value == 250);
        Check(terminal.CpuWrites == 9);
        Check((await Send(New("detach", a, id))).Error is null);
        Check((await Cpu(a, 100, 2)).Error == "not_attached");
        terminal.ProcessExited = true;
        Check((await Cpu(b, 100, 2)).Error == "session_exited");
        Check((await Slots(b, 2)).Error == "session_exited");
        Check(terminal.CpuWrites == 9);
        var occupied = await Send(New("domains", b));
        Check(occupied.RootReservedSlots == 1 &&
              occupied.Domains!.Single(d => d.Id == "local") is { ReservedSlots: 1, SlotLimit: 2 });
        await directory.ReapAsync();
        Check((await Send(New("domains", b))).RootReservedSlots == 0 && terminal.Disposals == 1);
        Console.WriteLine("PASS resource permissions, queued writer change, 0/1/500/4001, caps that reserve nothing, provider ceiling, OS refusal and slots");
    }

    private static void Check(bool success, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!success) throw new InvalidOperationException($"Resource control failed at line {line}");
    }
}
