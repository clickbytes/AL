using System.Diagnostics;
using AL.Extensions;
using AL.Session.Client;
using AL.Session.Contracts;
using static AL.SessionProbe.ExtensionSteps;

namespace AL.SessionProbe;

internal static class ExtensionProviderScenario
{
    internal static async Task<string> CheckProviderSessionAsync(SessionClient client, SessionClient observer,
        SessionInfo independent, ExtensionControl workerRequest, CancellationToken token)
    {
        const string capability = "fixture.terminal";
        const string domain = "background";
        const int initialCpu = 175;
        const ulong memory = 96UL * 1024 * 1024;
        var root = Path.Combine(AppContext.BaseDirectory, "extensions", "fixture-provider");
        var package = await Task.Run(() => ExtensionPackage.Read(root), token);
        var request = new ExtensionControl(package.Root, package.ManifestSha256, package.ExecutableSha256,
            package.Registration.RequestedPermissions.ToArray(), CapabilityId: capability);
        Require(CountFixtureProcesses(package) == 0, "no process before approval");
        var slots = await client.ReadDomainsAsync(token);
        var reserved = slots.Domains.Single(item => item.Id == domain).ReservedSlots;

        await RejectAsync(() => client.CreateExtensionSessionAsync(request with { Permissions = [] }, 96, 25, token, domain),
            SessionErrorCodes.ExtensionPermissionDenied);
        await RejectAsync(() => client.CreateExtensionSessionAsync(request with { ExecutableSha256 = new string('0', 64) },
            96, 25, token, domain), SessionErrorCodes.ExtensionChanged);
        await RejectAsync(() => client.CreateExtensionSessionAsync(workerRequest with { CapabilityId = "fixture.status" },
            96, 25, token, domain), SessionErrorCodes.ExtensionProviderDenied);
        var denied = await client.ReadDomainsAsync(token);
        Require(denied.RootReservedSlots == slots.RootReservedSlots && CountFixtureProcesses(package) == 0,
            "denied provider requests did not reserve a slot or start a process");

        await using var starter = await SessionClient.OpenAsync(token);
        var created = await starter.CreateExtensionSessionAsync(request, 96, 25, token, domain);
        var writer = starter;
        var terminal = created;
        using var process = Process.GetProcessById(created.ProcessId);
        try
        {
            Require(created.Shell == capability && created.CanWrite,
                $"provider session identity and writer: {created.Shell}, can_write={created.CanWrite}");
            await WaitForProviderLineAsync(starter, created, "EXTERNAL PROVIDER READY", token);
            var image = process.MainModule?.FileName;
            Require(string.Equals(image, package.Registration.ExecutablePath, StringComparison.OrdinalIgnoreCase),
                $"provider process image: {image}");
            var active = await client.ReadDomainsAsync(token);
            Require(active.RootReservedSlots == slots.RootReservedSlots + 1 &&
                active.Domains.Single(item => item.Id == domain).ReservedSlots == reserved + 1,
                "provider terminal uses the requested admission domain");
            var resources = await starter.ReadResourcesAsync(created.Id, token);
            Require(resources.RequestedCpuBasisPoints.Value == initialCpu && resources.LocalCpuBasisPoints.Value == initialCpu &&
                resources.RequestedMemoryBytes.Value == memory && resources.LocalMemoryBytes.Value == memory &&
                resources.RequestedProcesses.Value == 1 && resources.LocalProcesses.Value == 1,
                "provider terminal owns its declared Windows job");
            await RejectAsync(() => starter.SetLimitsAsync(created.Id, created.Epoch,
                resources.RequestedLimits with { CpuBasisPoints = initialCpu + 1 }, token),
                SessionErrorCodes.LimitsUnavailable);
            var lowered = await starter.SetLimitsAsync(created.Id, created.Epoch,
                resources.RequestedLimits with { CpuBasisPoints = 150 }, token);
            Require(lowered.LocalCpuBasisPoints.Value == 150, "provider CPU cap can be lowered");
            var observed = await observer.AttachAsync(created.Id, token);
            Require(!observed.CanWrite && observed.ProcessId == process.Id, "second client attaches as observer");
            await RejectAsync(() => observer.WriteAsync(created.Id, created.Epoch, "ping\r", token), SessionErrorCodes.Observer);
            await starter.DisposeAsync();
            do
            {
                observed = await observer.AttachAsync(created.Id, token);
                if (observed.Epoch <= created.Epoch) await Task.Delay(25, token);
            } while (observed.Epoch <= created.Epoch);
            terminal = await observer.TakeAsync(created.Id, observed.Epoch, token);
            writer = observer;
            Require(terminal.CanWrite && terminal.ProcessId == process.Id && !process.HasExited,
                "provider terminal survived creating client disconnect and changed writer");
            await ProviderInputAsync(observer, terminal, "ping", "PROVIDER PONG", token);
            await ProviderInputAsync(observer, terminal, "unicode", "PROVIDER ZAŻÓŁĆ", token);
            await observer.ResizeAsync(terminal.Id, terminal.Epoch, 101, 30, token);
            await ProviderInputAsync(observer, terminal, "size", "PROVIDER SIZE 101x30", token);
            await EchoTerminalAsync(client, independent, "R07-PROVIDER-UNRELATED", token);

            await observer.WriteAsync(terminal.Id, terminal.Epoch, "exit\r", token);
            await process.WaitForExitAsync(token);
            while ((await client.ReadDomainsAsync(token)).RootReservedSlots != slots.RootReservedSlots)
                await Task.Delay(25, token);
        }
        finally
        {
            if (!process.HasExited)
            {
                using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                try { await writer.CloseAsync(terminal.Id, terminal.Epoch, cleanup.Token); }
                catch (InvalidOperationException failure) when (failure.Message is SessionErrorCodes.SessionMissing or SessionErrorCodes.SessionClosed) { }
            }
        }

        var replacement = await client.CreateExtensionSessionAsync(request, 96, 25, token, domain);
        using var replacementProcess = Process.GetProcessById(replacement.ProcessId);
        try
        {
            Require(replacement.Id != created.Id, "provider reuses the released admission slot");
            await WaitForProviderLineAsync(client, replacement, "EXTERNAL PROVIDER READY", token);
        }
        finally
        {
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            await client.CloseAsync(replacement.Id, replacement.Epoch, cleanup.Token);
            await replacementProcess.WaitForExitAsync(cleanup.Token);
        }
        Require(CountFixtureProcesses(package) == 0 && (await client.ReadDomainsAsync(token)).RootReservedSlots == slots.RootReservedSlots,
            "provider reaped on both exit and explicit close");
        return $"provider_session=true provider_reconnected_pid={process.Id} provider_close_reaped={replacementProcess.Id} " +
            "provider_denials_clean=true provider_input_resize=true provider_cpu=175 provider_memory=100663296 provider_processes=1";
    }

    private static async Task ProviderInputAsync(SessionClient client, SessionInfo session, string input, string line,
        CancellationToken token)
    {
        await client.WriteAsync(session.Id, session.Epoch, input + "\r", token);
        await WaitForProviderLineAsync(client, session, line, token);
    }

    private static async Task WaitForProviderLineAsync(SessionClient client, SessionInfo session, string line,
        CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            while (true)
            {
                var view = await client.ReadAsync(session.Id, -1, deadline.Token);
                if (view.Frame?.Runs.GroupBy(run => run.Row).Any(row => string.Concat(row.OrderBy(run => run.Column)
                    .Select(run => run.Text)).Trim() == line) == true) return;
                await Task.Delay(25, deadline.Token);
            }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new TimeoutException($"Provider did not render '{line}'.");
        }
    }
}
