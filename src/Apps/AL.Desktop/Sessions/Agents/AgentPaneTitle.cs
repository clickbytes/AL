using AL.Agents;

namespace AL.Desktop;

/// <summary>The label of a terminal: what it runs and the account it uses.</summary>
internal static class AgentPaneTitle
{
    internal static string For(Guid? sessionId, string shell) =>
        Compose(shell, sessionId is { } id ? AgentAccounts.Shared.LabelFor(id) : null);

    /// <summary>An agent terminal is named by its account. A shell keeps its name and adds the account.</summary>
    internal static string Compose(string shell, string? account) =>
        account is null ? ShellLabel(shell)
        : AgentCatalog.BuiltIn.Find(shell) is null ? $"{ShellLabel(shell)} · {account}" : account;

    internal static string Named(string name, string? account) => account is null ? name : $"{name} · {account}";

    // The host reports the adapter ID as the shell of an agent terminal.
    internal static string ShellLabel(string shell) =>
        AgentCatalog.BuiltIn.Find(shell)?.DisplayName ?? WorkspaceStyle.ProfileLabel(shell);
}
