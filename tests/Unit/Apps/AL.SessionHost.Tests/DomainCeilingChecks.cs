using AL.Session.Contracts;
using AL.Session.Transport;
using static AL.SessionHost.Tests.DirectoryFixture;

namespace AL.SessionHost.Tests;

internal static class DomainCeilingChecks
{
    internal static async Task RunAsync()
    {
        using var fixture = new DirectoryFixture();
        var (a, b, directory) = (fixture.A, fixture.B, fixture.Directory);
        Task<Reply> Send(Request r, CancellationToken token = default) => fixture.Send(r, token);
        Request New(string op, Guid client, Guid id = default, long epoch = 0) => fixture.New(op, client, id, epoch);
        Request Create(string shell = "fake") => fixture.Create(shell);

        var domains = New("domains", a);
        var background = Create() with { Op = "create.domain", Domain = "background" };
        Check((await Send(background with { Domain = "missing" })).Error == "invalid_domain");
        Check((await Send(background with { Domain = null })).Error == "invalid_domain");
        Check((await Send(Create() with { Domain = "background" })).Error == "unexpected_domain");
        Check((await Send(background with { Text = "start-fails" })).Error == "shell_start_failed");
        var emptyDomains = await Send(domains);
        Check(emptyDomains is { RootSlotLimit: 32, RootReservedSlots: 0 });
        Check(emptyDomains.Domains!.Single(item => item.Id == "local") is { SlotLimit: 32, ReservedSlots: 0, EffectiveSlotLimit: 32 });
        Check(emptyDomains.Domains!.Single(item => item.Id == "background") is { SlotLimit: 16, ReservedSlots: 0, EffectiveSlotLimit: 16 });

        var backgroundWriter = (await Send(background)).Info!;
        for (int i = 0; i < 15; i++) Check((await Send(background)).Info is not null);
        Check((await Send(background)).Error == "session_limit");
        var localReply = await Send(Create());
        Check(localReply is { Domains: null, RootSlotLimit: null, RootReservedSlots: null });
        var localWriter = localReply.Info!;
        for (int i = 0; i < 15; i++) Check((await Send(Create() with { Op = "create.domain", Domain = "local" })).Info is not null);
        Check((await Send(Create())).Error == "session_limit");
        var fullDomains = await Send(domains);
        Check(fullDomains is { RootSlotLimit: 32, RootReservedSlots: 32 } &&
            fullDomains.Domains!.All(item => item.ReservedSlots == 16));

        var limitBackground = New("domains.limit", a, backgroundWriter.Id, backgroundWriter.Epoch) with { Domain = "background", Text = "1" };
        Check((await Send(limitBackground)).Error == "domain_limit_in_use");
        foreach (var refused in (string[])["0", "08", "17", "100", "-1"])
            Check((await Send(limitBackground with { Text = refused })).Error == "invalid_domain_limit");
        Check((await Send(limitBackground with { Text = "16" })).Error is null);
        Check((await Send(limitBackground with { Domain = "local" })).Error == "domain_mismatch");
        Check((await Send(limitBackground with { Epoch = backgroundWriter.Epoch + 1 })).Error == "stale_epoch");
        Check((await Send(limitBackground with { Client = b })).Error == "not_attached");
        await Send(New("attach", b, backgroundWriter.Id));
        Check((await Send(limitBackground with { Client = b })).Error == "observer");
        var limitLocal = New("domains.limit", a, localWriter.Id, localWriter.Epoch) with { Domain = "local", Text = "16" };
        Check((await Send(limitLocal with { Text = "33" })).Error == "invalid_domain_limit");
        var reduced = await Send(limitLocal);
        Check(reduced is { Error: null, RootSlotLimit: 32, RootReservedSlots: 32 } &&
            reduced.Domains!.All(item => item is { SlotLimit: 16, ReservedSlots: 16, EffectiveSlotLimit: 16 }));

        Check((await Send(New("close", a, backgroundWriter.Id, backgroundWriter.Epoch))).Error is null);
        Check((await Send(Create())).Error == "session_limit");
        Check((await Send(background)).Info is not null);
        await directory.ReapAsync(all: true);
        var afterDomains = await Send(domains);
        Check(afterDomains.RootReservedSlots == 0 && afterDomains.Domains!.All(item => item.ReservedSlots == 0));
        Console.WriteLine("PASS local and background ceilings share 32 root slots, with authenticated in-domain updates and no leaked reservations");
    }
}
