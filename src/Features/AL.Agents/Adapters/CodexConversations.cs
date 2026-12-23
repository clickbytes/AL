using System.Text.Json;

namespace AL.Agents;

/// <summary>
/// Codex shows the start of its conversation ID as the terminal title, and its app server lists the full IDs of the
/// account. Together they name the conversation of one process, also when several run in one folder.
/// </summary>
internal sealed class CodexConversations : IAgentConversationLookup
{
    /// <summary>Makes Codex show the ID. AL does not display terminal titles.</summary>
    internal static IReadOnlyList<string> TitleArguments { get; } = ["-c", "tui.terminal_title=['thread-id']"];

    // Codex cuts the title after 29 characters. Fewer would also fit the start of ordinary words and numbers.
    private const int MinimumPrefix = 24;

    public IReadOnlyList<string> Arguments { get; } = ["app-server"];
    public bool AnswersAfterEnd => true;

    // The conversation of a running turn is among the last changed ones.
    public string Input { get; } =
        """
        {"id":1,"method":"initialize","params":{"clientInfo":{"name":"al-terminal","title":"AL","version":"1"}}}
        {"method":"initialized"}
        {"id":2,"method":"thread/list","params":{"limit":25,"sortKey":"updated_at","modelProviders":[]}}

        """.ReplaceLineEndings("\n");

    public bool IsAnswer(string line)
    {
        try
        {
            using var json = JsonDocument.Parse(line);
            return json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("id", out var id) &&
                id.ValueKind == JsonValueKind.Number && id.TryGetInt32(out var number) && number == 2;
        }
        catch (JsonException) { return false; }
    }

    public string? Recognize(AgentProcessClue clue, IEnumerable<string> known) => Prefix(clue) is { } prefix ? Only(prefix, known) : null;

    public bool CanAsk(AgentProcessClue clue) => Prefix(clue) is not null;

    public string? Read(AgentProcessClue clue, string output)
    {
        if (Prefix(clue) is not { } prefix) return null;
        try
        {
            using var json = JsonDocument.Parse(output);
            if (json.RootElement.ValueKind != JsonValueKind.Object || !json.RootElement.TryGetProperty("result", out var result) ||
                result.ValueKind != JsonValueKind.Object || !result.TryGetProperty("data", out var threads) ||
                threads.ValueKind != JsonValueKind.Array) return null;
            return Only(prefix, threads.EnumerateArray()
                .Where(thread => thread.ValueKind == JsonValueKind.Object && thread.TryGetProperty("id", out var id) &&
                    id.ValueKind == JsonValueKind.String)
                .Select(thread => thread.GetProperty("id").GetString()!).ToArray());
        }
        catch (JsonException) { return null; }
    }

    private static string? Only(string prefix, IEnumerable<string> ids)
    {
        var found = ids.Where(id => id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).Distinct().Take(2).ToArray();
        return found.Length == 1 ? found[0] : null;
    }

    private static string? Prefix(AgentProcessClue clue)
    {
        var title = clue.Title.AsSpan().TrimEnd('.').TrimEnd('…');
        if (title.Length is < MinimumPrefix or > 36) return null;
        for (var index = 0; index < title.Length; index++)
            if (index is 8 or 13 or 18 or 23 ? title[index] != '-' : !char.IsAsciiHexDigit(title[index])) return null;
        return title.ToString();
    }
}
