using System.Text.Json;

namespace AL.Agents;

/// <summary>Translates between profiles and the bytes of the versioned document.</summary>
internal static class AgentProfileFormat
{
    /// <exception cref="InvalidDataException">The document is damaged.</exception>
    /// <exception cref="NotSupportedException">A newer version of AL wrote the document.</exception>
    internal static AgentProfile[] Read(Stream input)
    {
        try
        {
            using var parsed = JsonDocument.Parse(input, new JsonDocumentOptions { AllowDuplicateProperties = false });
            RefuseNewerFormat(parsed.RootElement);
            var document = parsed.RootElement.Deserialize(AgentProfileJson.Default.AgentProfileDocument)!;
            var profiles = document.Profiles.Select(ToProfile).ToArray();
            return AgentProfileRules.AreConsistent(profiles) ? profiles : throw Damaged();
        }
        catch (Exception failure) when (failure is JsonException or ArgumentException) { throw Damaged(failure); }
    }

    internal static void Write(Stream output, IEnumerable<AgentProfile> profiles) =>
        JsonSerializer.Serialize(output,
            new AgentProfileDocument(AgentProfileDocument.CurrentVersion, profiles.Select(ToEntry).ToArray()),
            AgentProfileJson.Default.AgentProfileDocument);

    internal static InvalidDataException Damaged(Exception? failure = null) =>
        new("Agent profiles are damaged. Back up and repair profiles.json before retrying.", failure);

    // Checked before deserialization, because a newer format may not fit the current shape.
    private static void RefuseNewerFormat(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("version", out var version) ||
            version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out int number))
            throw Damaged();
        if (number != AgentProfileDocument.CurrentVersion) throw Unsupported();
        if (!root.TryGetProperty("profiles", out var profiles) || profiles.ValueKind != JsonValueKind.Array) return;
        foreach (var profile in profiles.EnumerateArray())
            if (profile.ValueKind == JsonValueKind.Object && profile.TryGetProperty("account", out var account) &&
                account.ValueKind == JsonValueKind.Object && account.TryGetProperty("kind", out var kind) &&
                kind.ValueKind == JsonValueKind.String && !kind.ValueEquals(AgentAccountEntry.ConfigDirectoryKind))
                throw Unsupported();
    }

    private static AgentProfile ToProfile(AgentProfileEntry? entry) => entry is null
        ? throw Damaged()
        : new(entry.Id, entry.Name, entry.AdapterId, new ConfigDirectoryAccount(entry.Account.Directory));

    private static AgentProfileEntry ToEntry(AgentProfile profile) => new(profile.Id, profile.Name, profile.AdapterId,
        profile.Account is ConfigDirectoryAccount account
            ? new(AgentAccountEntry.ConfigDirectoryKind, account.Directory)
            : throw new NotSupportedException("This kind of account cannot be stored."));

    private static NotSupportedException Unsupported() =>
        new("Agent profiles use an unsupported format. Open them with a compatible version of AL.");
}
