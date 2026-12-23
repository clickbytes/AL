using System.Text.Json;
using System.Text.Json.Serialization;

namespace AL.Agents;

internal sealed record AgentRunDocument(int Version, AgentRun Run)
{
    internal const int CurrentVersion = 1;
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, RespectNullableAnnotations = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, IgnoreReadOnlyProperties = true)]
[JsonSerializable(typeof(AgentRunDocument))]
internal sealed partial class AgentRunJson : JsonSerializerContext;

/// <summary>Translates between a run and the bytes that are encrypted.</summary>
internal static class AgentRunFormat
{
    internal static byte[] Write(AgentRun run) =>
        JsonSerializer.SerializeToUtf8Bytes(new(AgentRunDocument.CurrentVersion, run), AgentRunJson.Default.AgentRunDocument);

    /// <summary>Null for a damaged run or one of a newer AL.</summary>
    internal static AgentRun? Read(ReadOnlySpan<byte> data)
    {
        try
        {
            return JsonSerializer.Deserialize(data, AgentRunJson.Default.AgentRunDocument) is
                { Version: AgentRunDocument.CurrentVersion, Run: { } run } && IsConsistent(run) ? run : null;
        }
        catch (JsonException) { return null; }
    }

    private static bool IsConsistent(AgentRun run) =>
        run.Id != Guid.Empty && run.ProfileId != Guid.Empty && run.AdapterId is { Length: > 0 and <= 24 } &&
        run.Folder is { Length: <= 4096 } folder && !folder.Any(char.IsControl) &&
        run.Conversations is { Count: <= AgentRun.MaximumConversations } conversations &&
        conversations.All(item => item is not null && ConversationId.IsValid(item.Id)) &&
        (run.StartedWith is null || ConversationId.IsValid(run.StartedWith)) &&
        run.Ended is null == run.End is null;
}
