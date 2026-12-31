using AL.Commands;
using AL.Workspaces;

namespace AL.Desktop;

internal sealed record RecipeProfile(string Shell, Guid? Account, string Label)
{
    internal bool Agent => Shell == "generic" && Account.HasValue;
    public override string ToString() => Label;

    internal static RecipeProfile[] Choices(IReadOnlyList<string> shells, Func<string, string> shellName,
        IReadOnlyList<AgentCommandProfile> accounts, SessionRecipe recipe)
    {
        var items = new List<RecipeProfile>();
        foreach (var shell in shells.Where(s => s != "generic" && WindowRestorePlanner.SnapshotProfiles.Contains(s)))
            items.Add(new(shell, null, shellName(shell)));
        foreach (var account in accounts)
        {
            var label = $"{account.AdapterName} · {account.ProfileName}";
            items.Add(new("generic", account.ProfileId, "New agent · " + label));
            // An account shell and an agent are distinct launches. Preserve an account shell explicitly.
            foreach (var shell in recipe.Leaves.Where(p => p.AgentProfileId.HasValue).Select(p => p.ProfileId).Distinct())
                if (shells.Contains(shell) && ShellSelection.AccountRefusal(shell) is null)
                    items.Add(new(shell, account.ProfileId, $"{shellName(shell)} · {label}"));
        }
        return items.ToArray();
    }

    internal static int Match(RecipeProfile[] choices, WorkspacePaneSnapshot pane) =>
        Array.FindIndex(choices, item => item.Shell == pane.ProfileId && item.Account == pane.AgentProfileId);
}
