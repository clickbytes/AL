namespace AL.Agents;

public enum AgentSignInState { Unknown, SignedIn, SignedOut }

public sealed record AgentCommandResult(int ExitCode, string Output, string Error);
