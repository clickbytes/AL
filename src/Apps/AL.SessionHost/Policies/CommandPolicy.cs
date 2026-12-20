using AL.Session.Transport;
using AL.Session.Contracts;
using System.Globalization;

namespace AL.SessionHost;

internal static class CommandPolicy
{
    internal static string? Check(Request r, bool data)
    {
        if (r.Version != 1) return "unsupported_version";
        if (r.RequestId == default) return "missing_id";
        if (data != (r.Op is "read" or "follow")) return "wrong_channel";
        if (r.Op == "create.folder")
        {
            if (r.WorkingDirectory is not { Length: > 0 and <= 4096 }) return "invalid_working_directory";
        }
        else if (r.WorkingDirectory is not null) return "unexpected_working_directory";
        if (r.Op is "extensions.capabilities" or "extensions.providers" or "extensions.start" or "extensions.call" or "extensions.stop")
            return CheckExtension(r);
        if (r.Op == "create.extension") return CheckExtensionCreate(r);
        if (r.Extension is not null) return "unexpected_extension";
        if ((r.Session == default) != (r.Op is "list" or "create" or "create.domain" or "create.folder" or "create.cli" or "cli.capabilities" or "shells" or "domains"))
            return "invalid_session";
        if (r.Op is "claim" or "take" or "write" or "resize" or "close" or "resources.cpu" or "domains.limit" or TerminalHistoryPage.Operation)
        {
            if (r.Epoch <= 0) return "invalid_epoch";
        }
        else if (r.Epoch != 0) return "invalid_epoch";

        if (r.Op is "create" or "create.domain" or "create.folder" or "create.cli" or "resize")
        {
            if (r.Columns is < 1 or > 240 || r.Rows is < 1 or > 100) return "invalid_size";
        }
        else if (r.Columns != 0 || r.Rows != 0) return "unexpected_size";
        if (r.After < -1 || (!data && r.After != -1)) return "invalid_offset";
        if ((r.Op is "create.domain" or "domains.limit") || (r.Op is "create.cli" or "create.folder") && r.Domain is not null)
        {
            if (!SessionDomainPolicy.IsKnown(r.Domain)) return "invalid_domain";
        }
        else if (r.Domain is not null) return "unexpected_domain";
        if (r.Op != "create.cli" && r.Cli is not null) return "unexpected_cli";
        return r.Op switch
        {
            TerminalHistoryPage.Operation => TerminalHistoryPage.TryParse(r.Text, out _, out _, out _) ? null : "invalid_cursor",
            "create" or "create.domain" or "create.folder" => r.Text is { Length: > 0 and <= 24 } ? null : "unsupported_shell",
            "create.cli" => r.Text is null && CliLaunchPolicy.ValidShape(r.Cli) ? null : "invalid_cli_launch",
            "write" => r.Text is { Length: > 0 and <= 16384 } ? null : "invalid_input",
            "resources.cpu" => IsCpuLimit(r.Text) ? null : "invalid_cpu_limit",
            "domains.limit" => SessionDomainPolicy.IsSlotLimit(r.Domain!, r.Text) ? null : "invalid_domain_limit",
            "cli.capabilities" or "domains" or "resources" or "shells" or "list" or "read" or "follow" or "attach" or "detach" or "claim" or "take" or "resize" or "close"
                => r.Text is null ? null : "unexpected_text",
            _ => "unknown_op"
        };
    }
    private static string? CheckExtension(Request r)
    {
        if ((r.Session == Guid.Empty ? r.Epoch != 0 : r.Epoch <= 0 || r.Op is "extensions.capabilities" or "extensions.providers") ||
            r.Columns != 0 || r.Rows != 0 ||
            r.After != -1 || r.Text is not null || r.Domain is not null || r.Cli is not null)
            return "invalid_extension_request";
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
        return valid ? null : "invalid_extension_request";
    }

    private static string? CheckExtensionCreate(Request r)
    {
        if (r.Session != Guid.Empty || r.Epoch != 0 || r.After != -1 || r.Text is not null || r.Cli is not null ||
            r.Extension is not
            {
                PackageRoot.Length: > 0 and <= 4096, ManifestSha256.Length: 64, ExecutableSha256.Length: 64,
                Permissions.Length: <= 64, CapabilityId.Length: > 0 and <= 96, Generation: null, Payload: null
            } value || !value.Permissions.All(p => p is { Length: > 0 and <= 96 }))
            return "invalid_extension_request";
        if (r.Columns is < 1 or > 240 || r.Rows is < 1 or > 100) return "invalid_size";
        return r.Domain is not null && !SessionDomainPolicy.IsKnown(r.Domain) ? "invalid_domain" : null;
    }
    internal static bool IsCpuLimit(string? text) => text is { Length: > 0 and <= 3 } &&
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) &&
        value is >= 1 and <= TerminalResourceSnapshot.CpuPolicyMaxBasisPoints;
}
