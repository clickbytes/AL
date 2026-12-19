using System.Text.Json.Serialization;

namespace AL.Session.Contracts;

public sealed record ExtensionControl(string? PackageRoot = null, string? ManifestSha256 = null,
    string? ExecutableSha256 = null, string[]? Permissions = null, Guid? Generation = null,
    string? CapabilityId = null, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] byte[]? Payload = null);

public sealed record ExtensionControlResult(int Version, Guid? Generation = null, int? ProcessId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] byte[]? Payload = null);
