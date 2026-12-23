using System.Text.Json;

namespace AL.Agents;

/// <summary><c>claude agents --json</c> lists the running processes of the account with their current conversation.</summary>
internal sealed class ClaudeCodeConversations : IAgentConversationLookup
{
    public IReadOnlyList<string> Arguments { get; } = ["agents", "--json"];
    public string? Input => null;
    public bool AnswersAfterEnd => false;
    public bool IsAnswer(string line) => false;
    // The process shows nothing that would reveal a change of its conversation.
    public string? Recognize(AgentProcessClue clue, IEnumerable<string> known) => null;
    public bool CanAsk(AgentProcessClue clue) => true;

    public string? Read(AgentProcessClue clue, string output)
    {
        try
        {
            using var json = JsonDocument.Parse(output);
            if (json.RootElement.ValueKind != JsonValueKind.Array) return null;
            foreach (var agent in json.RootElement.EnumerateArray())
                if (agent.ValueKind == JsonValueKind.Object && agent.TryGetProperty("pid", out var pid) &&
                    pid.ValueKind == JsonValueKind.Number && pid.TryGetInt32(out var id) && id == clue.ProcessId &&
                    agent.TryGetProperty("sessionId", out var session) && session.ValueKind == JsonValueKind.String)
                    return session.GetString();
        }
        catch (JsonException) { }
        return null;
    }
}
