using AL.Agents;

namespace AL.Desktop;

internal enum AgentAccountAction { None, Start, SignIn, Approve }

internal enum AgentAccountCondition { SignedIn, NotSignedIn, NeedsApproval, NotChecked, Checking, FolderMissing }

/// <summary>The one state of an account row, why it is so, and the one action that fits it.</summary>
internal sealed record AgentAccountStatus(AgentAccountCondition Condition, string? Reason, AgentAccountAction Action)
{
    internal string Word => Condition switch
    {
        AgentAccountCondition.SignedIn => "Signed in",
        AgentAccountCondition.NotSignedIn => "Not signed in",
        AgentAccountCondition.NeedsApproval => "Needs approval of the program",
        AgentAccountCondition.NotChecked => "Not checked yet",
        AgentAccountCondition.Checking => "Checking…",
        _ => "Folder missing"
    };

    internal static AgentAccountStatus Of(AgentAccountState account, AgentSignIn signIn)
    {
        // An agent that this version does not know cannot be started either.
        if (account == AgentAccountState.UnknownAgent)
            return new(AgentAccountCondition.NotChecked, "This version cannot check this agent.", AgentAccountAction.None);
        if (account == AgentAccountState.FolderMissing || signIn.Note == AgentSignInNote.FolderUnavailable)
            return new(AgentAccountCondition.FolderMissing, null, AgentAccountAction.None);
        if (signIn.Checking) return new(AgentAccountCondition.Checking, null, AgentAccountAction.Start);
        return signIn.Note switch
        {
            AgentSignInNote.NotApproved => new(AgentAccountCondition.NeedsApproval, null, AgentAccountAction.Approve),
            AgentSignInNote.ApprovalChanged => new(AgentAccountCondition.NeedsApproval,
                "The program changed since you approved it.", AgentAccountAction.Approve),
            _ => signIn.State switch
            {
                AgentSignInState.SignedIn => new(AgentAccountCondition.SignedIn, null, AgentAccountAction.Start),
                AgentSignInState.SignedOut => new(AgentAccountCondition.NotSignedIn, null, AgentAccountAction.SignIn),
                _ => new(AgentAccountCondition.NotChecked, WhyUnknown(signIn), AgentAccountAction.Start)
            }
        };
    }

    private static string? WhyUnknown(AgentSignIn signIn) => signIn.Note switch
    {
        AgentSignInNote.Unsupported => "This version cannot check this agent.",
        AgentSignInNote.Failed => "The check failed.",
        AgentSignInNote.SignInStarted => "Check again after signing in.",
        _ => signIn.Failure switch
        {
            AgentStatusFailure.NotStarted => "The program could not be started.",
            AgentStatusFailure.TimedOut => "The program did not answer in time.",
            AgentStatusFailure.TooMuchOutput or AgentStatusFailure.UnexpectedOutput => "The program gave an unexpected answer.",
            _ => null
        }
    };
}
