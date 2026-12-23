namespace AL.Agents;

/// <summary>A named account of one agent CLI. It holds no token and no other account data.</summary>
public sealed record AgentProfile(Guid Id, string Name, string AdapterId, AgentAccount Account);
