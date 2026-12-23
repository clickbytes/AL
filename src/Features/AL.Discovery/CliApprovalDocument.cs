using System.Text.Json;
using System.Text.Json.Serialization;

namespace AL.Discovery;

internal sealed record CliApprovalEntry(string ProviderId, string FullPath, long Size, DateTime LastWriteUtc, string Sha256)
{
    internal CliFileIdentity Identity => new(Size, LastWriteUtc, Sha256);

    internal bool IsFor(string path) => string.Equals(FullPath, path, StringComparison.OrdinalIgnoreCase);

    internal bool IsValid() =>
        ProviderId is { Length: > 0 and <= 24 } && FullPath is { Length: > 0 and <= 4096 } &&
        Path.IsPathFullyQualified(FullPath) && Size > 0 && LastWriteUtc.Kind == DateTimeKind.Utc &&
        Sha256 is { Length: 64 } && Sha256.All(char.IsAsciiHexDigit);
}

internal sealed record CliApprovalDocument(int Version, CliApprovalEntry[] Approvals)
{
    internal const int CurrentVersion = 1;
    internal const int MaximumEntries = 256;
    internal const int MaximumBytes = 2 * 1024 * 1024;

    internal bool IsValid() =>
        Version == CurrentVersion && Approvals is { Length: <= MaximumEntries } &&
        Approvals.All(entry => entry is not null && entry.IsValid()) &&
        Approvals.Select(entry => entry.FullPath).Distinct(StringComparer.OrdinalIgnoreCase).Count() == Approvals.Length;

    internal static (CliApprovalStoreState State, CliApprovalDocument? Document) Parse(Stream input)
    {
        if (input.Length > MaximumBytes) return (CliApprovalStoreState.Damaged, null);
        try
        {
            using var parsed = JsonDocument.Parse(input, new JsonDocumentOptions { AllowDuplicateProperties = false });
            var root = parsed.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(nameof(Version), out var version) ||
                version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var number))
                return (CliApprovalStoreState.Damaged, null);
            if (number != CurrentVersion) return (CliApprovalStoreState.Unsupported, null);
            var document = root.Deserialize(CliApprovalJson.Default.CliApprovalDocument);
            return document is not null && document.IsValid()
                ? (CliApprovalStoreState.Ready, document) : (CliApprovalStoreState.Damaged, null);
        }
        catch (JsonException) { return (CliApprovalStoreState.Damaged, null); }
    }
}

[JsonSourceGenerationOptions(WriteIndented = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(CliApprovalDocument))]
internal sealed partial class CliApprovalJson : JsonSerializerContext;
