using AL.Agents;

namespace AL.Desktop;

/// <summary>Why the state is unknown, when the status command itself cannot say.</summary>
internal enum AgentSignInNote { None, FolderUnavailable, Unsupported, NotApproved, ApprovalChanged, Failed, SignInStarted }

/// <summary>What the page knows about the sign-in of one profile.</summary>
internal sealed record AgentSignIn(AgentSignInState State, bool Checking, AgentSignInNote Note = AgentSignInNote.None,
    AgentStatusFailure Failure = AgentStatusFailure.None, AgentLoginSettings? Settings = null)
{
    internal string Text => Checking ? "Checking sign-in…" : State switch
    {
        AgentSignInState.SignedIn => "Signed in",
        AgentSignInState.SignedOut => "Signed out",
        _ => Reason is { } reason ? "Sign-in state unknown. " + reason : "Sign-in state unknown"
    };

    private string? Reason => Note switch
    {
        AgentSignInNote.FolderUnavailable => "The folder is unavailable.",
        AgentSignInNote.Unsupported => "This version cannot check this agent.",
        AgentSignInNote.NotApproved => "Start this agent once to approve its CLI.",
        AgentSignInNote.ApprovalChanged => "The CLI changed. Start this agent once to approve it again.",
        AgentSignInNote.Failed => "The check failed.",
        AgentSignInNote.SignInStarted => "Check again after signing in.",
        _ => Failure switch
        {
            AgentStatusFailure.NotStarted => "The CLI could not be started.",
            AgentStatusFailure.TimedOut => "The CLI did not answer in time.",
            AgentStatusFailure.TooMuchOutput or AgentStatusFailure.UnexpectedOutput => "The CLI gave an unexpected answer.",
            _ => null
        }
    };

    internal string? Warning => Settings switch
    {
        { Unreadable: true } => "The login settings of this folder could not be checked.",
        { Overrides.Count: > 0 } => "Settings in this folder override this login: " + string.Join(", ", Settings.Overrides),
        _ => null
    };
}
