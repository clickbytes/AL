using AL.Agents;
using AL.Workspaces;

namespace AL.Desktop;

/// <summary>The label of a terminal: what it runs and the account it uses.</summary>
internal static class AgentPaneTitle
{
    internal static string For(Guid? sessionId, string shell) =>
        Compose(shell, sessionId is { } id ? AgentAccounts.Shared.LabelFor(id) : null);

    /// <summary>An agent terminal is named by its account. A shell keeps its name and adds the account.</summary>
    internal static string Compose(string shell, string? account) =>
        account is null ? ShellLabel(shell)
        // A saved layout keeps the shell of an agent terminal as generic.
        : shell == "generic" || AgentCatalog.BuiltIn.Find(shell) is not null ? account : $"{ShellLabel(shell)} · {account}";

    /// <summary>The names of the panes of one saved screen, as the headers of its open panes have them.</summary>
    internal static IReadOnlyDictionary<Guid, string> Saved(IEnumerable<WorkspacePaneSnapshot> panes) =>
        PaneDisplayNames.Resolve(panes.Select(pane =>
        {
            var account = AgentAccounts.Shared.LabelFor(pane);
            return (pane.Id, pane.DisplayName is { } name ? Named(name, account) : null,
                (string?)Compose(pane.ProfileId, account));
        }));

    internal static string Named(string name, string? account) => account is null ? name : $"{name} · {account}";

    // The host reports the adapter ID as the shell of an agent terminal.
    internal static string ShellLabel(string shell) =>
        AgentCatalog.BuiltIn.Find(shell)?.DisplayName ?? WorkspaceStyle.ProfileLabel(shell);
}
