using System.Collections.Concurrent;
using System.ComponentModel;
using System.Globalization;
using AL.Runtime.Resources;
using AL.Session.Transport;
using AL.Session.Contracts;

namespace AL.SessionHost;

internal sealed partial class SessionDirectory(ITerminalProvider provider, IExtensionTerminalProvider? extensionProvider = null)
{
    private readonly ConcurrentDictionary<Guid, (OwnedSession Session, ReservationToken Reservation, string Domain)> sessions = new();
    private readonly ExtensionWorkers extensions = new();
    private readonly ResourceAdmission admission = SessionDomainPolicy.CreateAdmission();
    internal bool Empty => sessions.IsEmpty;

    internal Task DisconnectAsync(Guid client) =>
        Task.WhenAll(sessions.Values.Select(entry => entry.Session.DisconnectAsync(client)).Append(extensions.DisconnectAsync(client)));

    internal Task ReapAsync(bool all = false) =>
        Task.WhenAll(sessions.Values.Select(entry => entry.Session).Where(s => all || s.Exited).Select(RemoveAsync));

    private async Task RemoveAsync(OwnedSession session)
    {
        if (!sessions.TryRemove(session.Id, out var entry)) return;
        try { await session.EndAsync(); }
        finally { admission.Release(entry.Reservation); }
    }

    private async Task<Reply> CreateAsync(Request r, Reply reply, string domain, CancellationToken ct)
    {
        if (r.Op == "create.folder" && !RecoveryFolder.IsAvailable(r.WorkingDirectory))
            return reply with { Error = "invalid_working_directory" };
        // The admission identity exists before the provider starts a shell and is independent of its assigned ID.
        var ceiling = SessionDomainPolicy.SessionCeiling;
        if (admission.TryReserve(Guid.NewGuid(), domain, ceiling, ceiling, out var reservation) !=
            AdmissionResult.Accepted) return reply with { Error = "session_limit" };
        bool published = false;
        ITerminalSession? terminal = null;
        try
        {
            string label;
            if (r.Extension is { } extension)
            {
                string? failure;
                (terminal, failure) = await StartExtensionSessionAsync(extension, r.Columns, r.Rows, ct);
                if (terminal is null) return reply with { Error = failure ?? "extension_provider_unavailable" };
                ct.ThrowIfCancellationRequested();
                label = extension.CapabilityId!;
            }
            else if (r.Cli is { } cli)
            {
                using var approved = CliLaunchPolicy.OpenApprovedExecutable(cli);
                if (approved is null) return reply with { Error = "cli_approval_changed" };
                terminal = await provider.StartCommandAsync(cli.Executable, cli.Arguments, cli.WorkingDirectory,
                    r.Columns, r.Rows, ct);
                label = cli.ProviderId;
            }
            else
            {
                if (!provider.Supports(r.Text!)) return reply with { Error = "unsupported_shell" };
                terminal = r.WorkingDirectory is { } folder
                    ? await provider.StartInFolderAsync(r.Text!, folder, r.Columns, r.Rows, ct)
                    : await provider.StartAsync(r.Text!, r.Columns, r.Rows, ct);
                label = r.Text!;
            }
            var session = new OwnedSession(terminal, label, r.Client, extensions.RetireSessionAsync);
            published = sessions.TryAdd(session.Id, (session, reservation, domain));
            if (!published) return reply with { Error = "session_conflict" };
            return reply with { Info = session.Describe(r.Client) };
        }
        catch (ArgumentException) when (r.Cli is not null) { return reply with { Error = "invalid_cli_launch" }; }
        catch (NotSupportedException) when (r.Cli is not null) { return reply with { Error = "cli_unavailable" }; }
        catch (ArgumentException) when (r.Op == "create.folder") { return reply with { Error = "invalid_working_directory" }; }
        catch (NotSupportedException) when (r.Op == "create.folder") { return reply with { Error = "working_directory_unavailable" }; }
        catch (InvalidDataException) { return reply with { Error = "console_unavailable" }; }
        catch (FileNotFoundException) { return reply with { Error = "shell_unavailable" }; }
        catch (Win32Exception) { return reply with { Error = "shell_start_failed" }; }
        finally
        {
            if (!published)
            {
                try { if (terminal is not null) await terminal.DisposeAsync(); }
                finally { admission.Release(reservation); }
            }
        }
    }

    private Reply DescribeDomains(Reply reply)
    {
        var snapshot = admission.Snapshot();
        return reply with
        {
            Domains = snapshot.Domains.Select(domain => new TerminalDomainSnapshot(domain.DomainId,
                SessionDomainPolicy.Slots(domain.Ceiling), SessionDomainPolicy.Slots(domain.Reserved),
                SessionDomainPolicy.Slots(domain.EffectiveCeiling))).ToArray(),
            RootSlotLimit = SessionDomainPolicy.Slots(snapshot.RootCeiling),
            RootReservedSlots = SessionDomainPolicy.Slots(snapshot.Reserved)
        };
    }

    internal async Task<Reply> HandleAsync(Request r, Reply reply, bool data, CancellationToken ct)
    {
        var error = CommandPolicy.Check(r, data);
        if (error is not null) return reply with { Error = error };
        if (r.Op == "extensions.providers")
            return extensionProvider is null ? reply with { Error = "extension_provider_unavailable" }
                : reply with { Extension = new ExtensionControlResult(1) };
        var extension = r.Op.StartsWith("extensions.", StringComparison.Ordinal);
        if (extension && r.Session == Guid.Empty) return await extensions.HandleAsync(r, reply, ct);
        if (r.Op == "cli.capabilities") return reply with { CliVersion = 1 };
        if (r.Op == "domains") return DescribeDomains(reply);
        if (r.Op == "shells") return reply with { Shells = provider.Available() };
        if (r.Op == "list")
            return await SessionControlRoute.ListAsync(r.Client, sessions.Values.Select(item => item.Session), reply, ct);
        if (r.Op is "create" or "create.domain" or "create.folder" or "create.cli" or "create.extension")
            return await CreateAsync(r, reply, r.Domain ?? SessionDomainPolicy.Local, ct);
        if (!sessions.TryGetValue(r.Session, out var entry)) return reply with { Error = "session_missing" };
        var session = entry.Session;
        if (r.Op == "domains.limit")
            return await session.ChangeDomainLimitAsync(r, reply, ct, () =>
            {
                if (r.Domain != entry.Domain) return reply with { Error = "domain_mismatch" };
                var ceiling = SessionDomainPolicy.ForSlots(int.Parse(r.Text!, CultureInfo.InvariantCulture));
                return admission.TryUpdateDomain(entry.Domain, ceiling) == AdmissionResult.Accepted
                    ? DescribeDomains(reply) : reply with { Error = "domain_limit_in_use" };
            });
        Reply result;
        try
        {
            if (extension)
                result = await session.WithWriterAsync(r, reply, ct, () => extensions.HandleAsync(r, reply, ct));
            else if (!data && SessionControlRoute.Dispatch(r, reply, session, ct) is { } control)
                result = await control;
            else
                result = await session.ExecuteAsync(r, reply, ct);
        }
        catch (Exception) when (session.DrainFailed)
        {
            await RemoveAsync(session);
            return reply with { Error = "session_closed" };
        }
        if (r.Op == "close" && result.Error is null) await RemoveAsync(session);
        return result;
    }
}
