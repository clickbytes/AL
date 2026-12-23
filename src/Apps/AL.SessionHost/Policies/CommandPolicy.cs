using AL.Session.Transport;
using AL.Session.Contracts;
using System.Globalization;

namespace AL.SessionHost;

internal static class CommandPolicy
{
    internal static string? Check(Request r, bool data)
    {
        if (r.Version != 1) return SessionErrorCodes.UnsupportedVersion;
        if (r.RequestId == default) return SessionErrorCodes.MissingId;
        if (data != (r.Op is "read" or "follow" or "read.ssh" or "follow.ssh" or "read.signals" or "follow.signals")) return SessionErrorCodes.WrongChannel;
        if (r.Op != "create.ssh" && r.Ssh is not null) return SessionErrorCodes.InvalidCliLaunch;
        if (r.Op is not ("create.agent" or "create.agent.shell") && r.Agent is not null) return SessionErrorCodes.InvalidAgentLaunch;
        if (r.Op == "create.folder" || r.Op == "create.agent.shell" && r.WorkingDirectory is not null)
        {
            if (r.WorkingDirectory is not { Length: > 0 and <= 4096 }) return SessionErrorCodes.InvalidWorkingDirectory;
        }
        else if (r.WorkingDirectory is not null) return SessionErrorCodes.UnexpectedWorkingDirectory;
        if (r.Op is "extensions.capabilities" or "extensions.providers" or "extensions.start" or "extensions.call" or "extensions.stop")
            return CheckExtension(r);
        if (r.Op == "create.extension") return CheckExtensionCreate(r);
        if (r.Extension is not null) return SessionErrorCodes.UnexpectedExtension;
        if ((r.Session == default) != (r.Op is "list" or "create" or "create.domain" or "create.folder" or "create.cli" or "create.ssh" or "create.agent" or "create.agent.shell" or "cli.capabilities" or "ssh.capabilities" or "agent.capabilities" or "agent.sessions" or "terminal.programs" or "shells" or "domains"))
            return SessionErrorCodes.InvalidSession;
        if (r.Op is "claim" or "take" or "write" or "resize" or "close" or "resources.cpu" or "domains.limit" or TerminalHistoryPage.Operation)
        {
            if (r.Epoch <= 0) return SessionErrorCodes.InvalidEpoch;
        }
        else if (r.Epoch != 0) return SessionErrorCodes.InvalidEpoch;

        if (r.Op is "create" or "create.domain" or "create.folder" or "create.cli" or "create.ssh" or "create.agent" or "create.agent.shell" or "resize")
        {
            if (r.Columns is < 1 or > 240 || r.Rows is < 1 or > 100) return SessionErrorCodes.InvalidSize;
        }
        else if (r.Columns != 0 || r.Rows != 0) return SessionErrorCodes.UnexpectedSize;
        if (r.After < -1 || (!data && r.After != -1)) return SessionErrorCodes.InvalidOffset;
        if ((r.Op is "create.domain" or "domains.limit") || (r.Op is "create.cli" or "create.folder" or "create.ssh" or "create.agent" or "create.agent.shell") && r.Domain is not null)
        {
            if (!SessionDomainPolicy.IsKnown(r.Domain)) return SessionErrorCodes.InvalidDomain;
        }
        else if (r.Domain is not null) return SessionErrorCodes.UnexpectedDomain;
        if (r.Op is not ("create.cli" or "create.agent") && r.Cli is not null) return SessionErrorCodes.UnexpectedCli;
        return r.Op switch
        {
            TerminalHistoryPage.Operation => TerminalHistoryPage.TryParse(r.Text, out _, out _, out _) ? null : SessionErrorCodes.InvalidCursor,
            "create" or "create.domain" or "create.folder" => r.Text is { Length: > 0 and <= 24 } ? null : SessionErrorCodes.UnsupportedShell,
            "create.cli" => r.Text is null && CliLaunchPolicy.ValidShape(r.Cli) ? null : SessionErrorCodes.InvalidCliLaunch,
            "create.ssh" => r.Text is null && r.Cli is null && SshDestination.IsValidShape(r.Ssh) ? null : SessionErrorCodes.InvalidCliLaunch,
            "create.agent" => r.Text is null && IsAgentSelection(r.Agent) && CliLaunchPolicy.ValidShape(r.Cli) &&
                r.Cli!.Arguments.Length == 0 ? null : SessionErrorCodes.InvalidAgentLaunch,
            "create.agent.shell" => r.Text is { Length: > 0 and <= 24 } &&
                r.Agent is { Start: AgentStartMode.New } && IsAgentSelection(r.Agent) ? null : SessionErrorCodes.InvalidAgentLaunch,
            "write" => r.Text is { Length: > 0 and <= 16384 } ? null : SessionErrorCodes.InvalidInput,
            "resources.cpu" => IsCpuLimit(r.Text) ? null : SessionErrorCodes.InvalidCpuLimit,
            "domains.limit" => SessionDomainPolicy.IsSlotLimit(r.Domain!, r.Text) ? null : SessionErrorCodes.InvalidDomainLimit,
            "cli.capabilities" or "ssh.capabilities" or "agent.capabilities" or "agent.sessions" or "terminal.programs" or "terminal.prompts" or "read.signals" or "follow.signals" or "domains" or "resources" or "shells" or "list" or "read" or "follow" or "read.ssh" or "follow.ssh" or "attach" or "detach" or "claim" or "take" or "resize" or "close"
                => r.Text is null ? null : SessionErrorCodes.UnexpectedText,
            _ => SessionErrorCodes.UnknownOp
        };
    }
    private static bool IsAgentSelection(AgentSelection? agent) => agent is not null && agent.ProfileId != Guid.Empty &&
        Enum.IsDefined(agent.Start) && agent.ConversationId is null or { Length: > 0 and <= 64 } &&
        agent.Start is AgentStartMode.Resume or AgentStartMode.Fork == (agent.ConversationId is not null);

    private static string? CheckExtension(Request r)
    {
        if ((r.Session == Guid.Empty ? r.Epoch != 0 : r.Epoch <= 0 || r.Op is "extensions.capabilities" or "extensions.providers") ||
            r.Columns != 0 || r.Rows != 0 ||
            r.After != -1 || r.Text is not null || r.Domain is not null || r.Cli is not null)
            return SessionErrorCodes.InvalidExtensionRequest;
        var value = r.Extension;
        var valid = r.Op switch
        {
            "extensions.capabilities" or "extensions.providers" => value is null,
            "extensions.start" => value is
            {
                PackageRoot.Length: > 0 and <= 4096, ManifestSha256.Length: 64, ExecutableSha256.Length: 64,
                Permissions.Length: <= 64, Generation: null, CapabilityId: null, Payload: null
            } && value.Permissions.All(p => p is { Length: > 0 and <= 96 }),
            "extensions.call" => value is
            {
                PackageRoot: null, ManifestSha256: null, ExecutableSha256: null, Permissions: null,
                Generation: { }, CapabilityId.Length: > 0 and <= 96, Payload.Length: <= 65536
            } && value.Generation != Guid.Empty,
            "extensions.stop" => value is
            {
                PackageRoot: null, ManifestSha256: null, ExecutableSha256: null, Permissions: null,
                Generation: { }, CapabilityId: null, Payload: null
            } && value.Generation != Guid.Empty,
            _ => false
        };
        return valid ? null : SessionErrorCodes.InvalidExtensionRequest;
    }

    private static string? CheckExtensionCreate(Request r)
    {
        if (r.Session != Guid.Empty || r.Epoch != 0 || r.After != -1 || r.Text is not null || r.Cli is not null ||
            r.Extension is not
            {
                PackageRoot.Length: > 0 and <= 4096, ManifestSha256.Length: 64, ExecutableSha256.Length: 64,
                Permissions.Length: <= 64, CapabilityId.Length: > 0 and <= 96, Generation: null, Payload: null
            } value || !value.Permissions.All(p => p is { Length: > 0 and <= 96 }))
            return SessionErrorCodes.InvalidExtensionRequest;
        if (r.Columns is < 1 or > 240 || r.Rows is < 1 or > 100) return SessionErrorCodes.InvalidSize;
        return r.Domain is not null && !SessionDomainPolicy.IsKnown(r.Domain) ? SessionErrorCodes.InvalidDomain : null;
    }
    internal static bool IsCpuLimit(string? text) => text is { Length: > 0 and <= 4 } &&
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) &&
        value is >= 1 and <= TerminalResourceSnapshot.CpuPolicyMaxBasisPoints;
}
