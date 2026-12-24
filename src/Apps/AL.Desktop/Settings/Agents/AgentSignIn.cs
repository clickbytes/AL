using AL.Agents;

namespace AL.Desktop;

/// <summary>Why the state is unknown, when the status command itself cannot say.</summary>
internal enum AgentSignInNote { None, FolderUnavailable, Unsupported, NotApproved, ApprovalChanged, Failed, SignInStarted }

/// <summary>One sentence for the row, and one for each finding that says where the setting is.</summary>
internal sealed record AgentSignInWarning(string Summary, IReadOnlyList<string> Details);

/// <summary>What the page knows about the sign-in of one profile.</summary>
internal sealed record AgentSignIn(AgentSignInState State, bool Checking, AgentSignInNote Note = AgentSignInNote.None,
    AgentStatusFailure Failure = AgentStatusFailure.None, AgentLoginSettings? Settings = null)
{
    internal AgentSignInWarning? Warning
    {
        get
        {
            if (Settings is not { } found) return null;
            var details = new List<string>();
            if (found.Unreadable) details.Add("The login settings of this folder could not be checked.");
            if (found.Overrides.Count > 0)
                details.Add("Settings in this folder can replace or restrict this login: " + string.Join(", ", found.Overrides));
            if (found.ManagedOverrides.Count > 0)
                details.Add("Settings managed on this computer can replace or restrict this login: " +
                    string.Join(", ", found.ManagedOverrides));
            if (found.ManagedUnreadable) details.Add("The settings managed on this computer could not be checked.");
            if (details.Count == 0) return null;
            return new(found.Overrides.Count > 0 || found.ManagedOverrides.Count > 0
                ? "Other settings can override this sign-in."
                : "AL could not check all settings that affect this sign-in.", details);
        }
    }
}
