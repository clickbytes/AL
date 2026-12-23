namespace AL.Session.Contracts;

public enum AgentStartMode { New, PickConversation, Resume, Fork, SignIn }

/// <summary>Names a saved profile. The host alone resolves its directory, arguments and environment.</summary>
public sealed record AgentSelection(Guid ProfileId,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    AgentStartMode Start = AgentStartMode.New,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? ConversationId = null);

/// <summary>Which profile a live session was started with. Kept apart from SessionInfo for older clients.</summary>
public sealed record SessionProfile(Guid SessionId, Guid ProfileId);
