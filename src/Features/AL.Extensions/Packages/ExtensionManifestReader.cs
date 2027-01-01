using System.Text.Json;

namespace AL.Extensions;

/// <summary>Reads metadata only. A successful registration never activates or grants permissions to an extension.</summary>
public static class ExtensionManifestReader
{
    public const int MaximumManifestBytes = 32 * 1024;
    /// <summary>The smallest memory limit that the host can put on a job and change later.</summary>
    public const long MinimumMemoryBytes = 64L << 20;
    private static readonly string[] Runtimes = ["win-x64", "win-arm64", "linux-x64", "linux-arm64", "osx-x64", "osx-arm64"];

    public static ExtensionRegistration Read(ReadOnlySpan<byte> manifestUtf8, string packageRoot, string runtimeId, ExtensionHostPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        if (policy.HostApi is null || !ValidProtocol(policy.Protocol) || !PositiveLimits(policy.Limits))
            throw new ArgumentException("Extension host policy is invalid.", nameof(policy));

        var document = Parse(manifestUtf8);
        if (document.ManifestVersion != 1)
            throw Error(ExtensionManifestError.UnsupportedSchema, "Extension manifest schema is unsupported.");
        if (!Identifier(document.Id) || document.Name is not { Length: > 0 and <= 80 } ||
            string.IsNullOrWhiteSpace(document.Name) || document.Name.Any(char.IsControl) ||
            !TryVersion(document.Version, 3, out var version))
            throw Error(ExtensionManifestError.InvalidMetadata, "Extension identity or version is invalid.");

        ValidateHostApi(document.HostApi, policy.HostApi);
        var protocolMinor = NegotiateProtocol(document.Protocol, policy.Protocol);
        var placement = ValidatePlacement(document.Placement);
        if (!PositiveLimits(document.Limits) || document.Limits.CpuBasisPoints > policy.Limits.CpuBasisPoints ||
            document.Limits.MemoryBytes > policy.Limits.MemoryBytes || document.Limits.Processes > policy.Limits.Processes)
            throw Error(ExtensionManifestError.InvalidLimits, "Extension limits are invalid or exceed host policy.");
        if (document.Limits.MemoryBytes < MinimumMemoryBytes)
            throw Error(ExtensionManifestError.InvalidLimits, "Extension memory limit is below 64 MiB.");
        if (document.Dependencies is not { Length: 0 })
            throw Error(ExtensionManifestError.UnsupportedDependency, "External extension dependencies are not supported.");

        var permissions = ValidatePermissions(document.RequestedPermissions);
        var root = ExtensionPackagePaths.ValidateRoot(packageRoot);
        var executable = ResolveEntrypoint(document.Entrypoints, root, runtimeId);
        var capabilities = ValidateCapabilities(document.Capabilities, permissions, root);
        return new ExtensionRegistration(document.Id, document.Name, version!, runtimeId, executable, document.Protocol.Major,
            protocolMinor, placement, document.Placement.Stateless, document.Limits, capabilities,
            Array.AsReadOnly(document.RequestedPermissions));
    }

    private static ManifestDocument Parse(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length is 0 or > MaximumManifestBytes)
            throw Error(ExtensionManifestError.Malformed, "Extension manifest size is invalid.");
        try
        {
            return JsonSerializer.Deserialize(bytes, ExtensionManifestJson.Default.ManifestDocument)
                ?? throw Error(ExtensionManifestError.Malformed, "Extension manifest must be a JSON object.");
        }
        catch (JsonException)
        {
            throw Error(ExtensionManifestError.Malformed, "Extension manifest JSON is invalid.");
        }
    }

    private static void ValidateHostApi(string? range, Version host)
    {
        var parts = range?.Split(' ');
        if (parts is not { Length: 2 } || !parts[0].StartsWith(">=", StringComparison.Ordinal) ||
            !parts[1].StartsWith('<') ||
            !TryVersion(parts[0][2..], 2, out var minimum) || !TryVersion(parts[1][1..], 2, out var maximum) ||
            minimum >= maximum || host < minimum || host >= maximum)
            throw Error(ExtensionManifestError.IncompatibleHost, "Extension host API range is invalid or incompatible.");
    }

    private static int NegotiateProtocol(ExtensionProtocolRange requested, ExtensionProtocolRange supported)
    {
        if (!ValidProtocol(requested) || requested.Major != supported.Major ||
            Math.Max(requested.MinimumMinor, supported.MinimumMinor) > Math.Min(requested.MaximumMinor, supported.MaximumMinor))
            throw Error(ExtensionManifestError.IncompatibleProtocol, "Extension protocol range does not overlap the host protocol.");
        return Math.Min(requested.MaximumMinor, supported.MaximumMinor);
    }

    private static ExtensionPlacementKind ValidatePlacement(PlacementDocument? placement)
    {
        if (placement?.Activation != "on-demand")
            throw Error(ExtensionManifestError.InvalidPlacement, "Extensions must declare on-demand activation.");
        return placement.Preferred switch
        {
            "shared-worker" => ExtensionPlacementKind.SharedWorker,
            "per-session" => ExtensionPlacementKind.PerSession,
            _ => throw Error(ExtensionManifestError.InvalidPlacement, "Extension placement is unsupported.")
        };
    }

    private static HashSet<string> ValidatePermissions(string[]? requested)
    {
        if (requested is null || requested.Length > 32)
            throw Error(ExtensionManifestError.InvalidPermission, "Extension permission count is invalid.");
        var permissions = new HashSet<string>(StringComparer.Ordinal);
        foreach (var permission in requested)
            if (!Identifier(permission) || !permissions.Add(permission))
                throw Error(ExtensionManifestError.InvalidPermission, "Extension permissions contain an invalid or duplicate identifier.");
        return permissions;
    }

    private static string ResolveEntrypoint(Dictionary<string, string>? entrypoints, string packageRoot, string runtimeId)
    {
        if (!Runtimes.Contains(runtimeId) || entrypoints is null || entrypoints.Count is < 1 or > 6 || !entrypoints.ContainsKey(runtimeId))
            throw Error(ExtensionManifestError.MissingEntrypoint, "Extension does not provide an entrypoint for this runtime.");
        string? executable = null;
        foreach (var (rid, path) in entrypoints)
        {
            if (!Runtimes.Contains(rid) || (rid.StartsWith("win-", StringComparison.Ordinal) &&
                !string.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase)))
                throw Error(ExtensionManifestError.InvalidPath, "Unsupported runtime or executable entrypoint file type.");
            var file = ExtensionPackagePaths.RequireFile(packageRoot, path);
            if (rid == runtimeId) executable = file;
        }
        return executable!;
    }

    private static IReadOnlyList<ExtensionCapability> ValidateCapabilities(CapabilityDocument[]? declarations,
        HashSet<string> permissions, string packageRoot)
    {
        if (declarations is null || declarations.Length > 32)
            throw Error(ExtensionManifestError.InvalidCapability, "Extension command or provider count is invalid.");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var operations = new HashSet<string>(StringComparer.Ordinal);
        var capabilities = new List<ExtensionCapability>(declarations.Length);
        foreach (var item in declarations)
        {
            if (item is null || !Identifier(item.Id) || !ids.Add(item.Id) || item.Operation is { } operation &&
                (!ValidOperation(operation) || !operations.Add(operation)))
                throw Error(ExtensionManifestError.InvalidCapability, "Extension contains an invalid or duplicate command or provider, or operation.");
            var kind = item.Kind switch
            {
                "command" when item.Operation is not null => ExtensionCapabilityKind.Command,
                "query" => ExtensionCapabilityKind.Query,
                "session-provider" => ExtensionCapabilityKind.SessionProvider,
                _ => throw Error(ExtensionManifestError.InvalidCapability, "The kind of a command or provider is unsupported or lacks an operation.")
            };
            var exposure = item.AiExposure switch
            {
                null or "hidden" => ExtensionAiExposure.Hidden,
                "confirm" => ExtensionAiExposure.Confirm,
                _ => throw Error(ExtensionManifestError.InvalidCapability, "The exposure of a command or provider is unsupported.")
            };
            if (item.Permission is { } permission && !permissions.Contains(permission))
                throw Error(ExtensionManifestError.InvalidPermission, "A command or provider requests an undeclared permission.");
            var schemaPath = item.Schema is null ? null : ResolveSchema(packageRoot, item.Schema);
            capabilities.Add(new ExtensionCapability(item.Id, kind, item.Operation, schemaPath, item.Permission, exposure));
        }
        return capabilities.AsReadOnly();
    }

    private static string ResolveSchema(string packageRoot, string relative) =>
        string.Equals(Path.GetExtension(relative), ".json", StringComparison.OrdinalIgnoreCase)
            ? ExtensionPackagePaths.RequireFile(packageRoot, relative)
            : throw Error(ExtensionManifestError.InvalidPath, "The schema of a command or provider must be a package JSON file.");

    private static bool ValidProtocol(ExtensionProtocolRange? protocol) => protocol is { Major: > 0 and <= 65535,
        MinimumMinor: >= 0, MaximumMinor: <= 65535 } && protocol.MinimumMinor <= protocol.MaximumMinor;

    private static bool PositiveLimits(ExtensionLimits? limits) => limits is { CpuBasisPoints: > 0 and <= 10000,
        MemoryBytes: > 0, Processes: > 0 };

    private static bool TryVersion(string? text, int parts, out Version? version)
    {
        version = null;
        var fields = text?.Split('.');
        return fields?.Length == parts && fields.All(DecimalComponent) && Version.TryParse(text, out version);
    }

    private static bool DecimalComponent(string part) => part is { Length: > 0 and <= 6 } &&
        (part.Length == 1 || part[0] != '0') && part.All(char.IsAsciiDigit);

    private static bool Identifier(string? id) => id is { Length: > 0 and <= 64 } && id.Split('.').All(part =>
        part.Length > 0 && part[0] is >= 'a' and <= 'z' && part.All(character =>
            character is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-'));

    private static bool ValidOperation(string operation)
    {
        if (operation.Length > 72) return false;
        var parts = operation.Split('@');
        return parts is { Length: 2 } && Identifier(parts[0]) && DecimalComponent(parts[1]) && parts[1] != "0";
    }

    private static ExtensionManifestException Error(ExtensionManifestError code, string message) => new(code, message);
}
