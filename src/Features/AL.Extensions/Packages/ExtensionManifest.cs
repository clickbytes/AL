using System.Text.Json.Serialization;

namespace AL.Extensions;

public enum ExtensionState { Dormant }
public enum ExtensionCapabilityKind { Command, Query, SessionProvider }
public enum ExtensionPlacementKind { SharedWorker, PerSession }
public enum ExtensionAiExposure { Hidden, Confirm }

public sealed record ExtensionProtocolRange(int Major, int MinimumMinor, int MaximumMinor);
public sealed record ExtensionLimits(int CpuBasisPoints, long MemoryBytes, int Processes);
public sealed record ExtensionHostPolicy(Version HostApi, ExtensionProtocolRange Protocol, ExtensionLimits Limits);

public sealed record ExtensionCapability(string Id, ExtensionCapabilityKind Kind, string? Operation, string? SchemaPath,
    string? Permission, ExtensionAiExposure AiExposure);

public sealed record ExtensionRegistration(string Id, string Name, Version Version, string RuntimeId,
    string ExecutablePath, int ProtocolMajor, int ProtocolMinor, ExtensionPlacementKind Placement,
    bool Stateless, ExtensionLimits RequestedLimits, IReadOnlyList<ExtensionCapability> Capabilities,
    IReadOnlyList<string> RequestedPermissions)
{
    public ExtensionState State => ExtensionState.Dormant;
}

public enum ExtensionManifestError { Malformed, UnsupportedSchema, InvalidMetadata, IncompatibleHost, IncompatibleProtocol,
    InvalidPlacement, InvalidLimits, InvalidCapability, InvalidPermission, UnsupportedDependency, InvalidPath, MissingEntrypoint }

public sealed class ExtensionManifestException(ExtensionManifestError error, string message) : FormatException(message)
{
    public ExtensionManifestError Error { get; } = error;
}

internal sealed record ManifestDocument(int ManifestVersion, string Id, string Name, string Version, string HostApi,
    ExtensionProtocolRange Protocol, Dictionary<string, string> Entrypoints, PlacementDocument Placement,
    CapabilityDocument[] Capabilities, string[] RequestedPermissions, string[] Dependencies, ExtensionLimits Limits);

internal sealed record PlacementDocument(string Preferred, string Activation, bool Stateless);
internal sealed record CapabilityDocument(string Id, string Kind, string? Operation = null, string? Schema = null,
    string? Permission = null, string? AiExposure = null);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, MaxDepth = 12,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(ManifestDocument))]
internal sealed partial class ExtensionManifestJson : JsonSerializerContext;
