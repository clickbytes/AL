using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>Decides what a host is asked for when a shell of the shared list is wanted.</summary>
internal static class ShellSelection
{
    /// <summary>The shells of the host without the names that only ask for the user's startup files.</summary>
    internal static string[] Listed(IReadOnlyList<string> hostShells) =>
        hostShells.Where(name => !KnownShells.Parse(name).UserProfile).ToArray();

    internal static bool SupportsUserProfile(IReadOnlyList<string> hostShells) =>
        hostShells.Any(name => KnownShells.Parse(name).UserProfile);

    internal static string Request(string shell, bool userProfile, IReadOnlyList<string> hostShells) =>
        userProfile && hostShells.Contains(KnownShells.WithProfile(shell)) ? KnownShells.WithProfile(shell) : shell;

    /// <summary>The shells to choose from. The user's executable joins them while a host is connected.</summary>
    internal static IReadOnlyList<string> Offered(IReadOnlyList<string> listed, bool customSet) =>
        customSet && listed.Count > 0 ? [.. listed, KnownShells.Custom] : listed;

    /// <summary>The custom shell explains its own refusals when it starts.</summary>
    internal static bool CanStart(string shell, IReadOnlyList<string> listed) =>
        shell == KnownShells.Custom || listed.Contains(shell);

    /// <summary>Why the shell must not start on an agent account, or null. It never starts without the account instead.</summary>
    internal static string? AccountRefusal(string shell)
    {
        if (shell == KnownShells.Custom)
            return "Agent accounts are not supported for the custom shell. Nothing was started. Choose another shell.";
        return KnownShells.Find(shell) is { UsesAccounts: false } refused
            ? $"{refused.DisplayName} cannot use an agent account. Nothing was started. Choose another shell." : null;
    }

    /// <summary>
    /// The shell for an explicit request to open one with an account: the default, or the first built-in shell that can
    /// use an account when the default cannot. Null when the default is not on this host.
    /// </summary>
    internal static string? ForAccount(string wanted, IReadOnlyList<string> listed)
    {
        if (AccountRefusal(wanted) is null) return listed.Contains(wanted) ? wanted : null;
        return KnownShells.BuiltIn.FirstOrDefault(shell => shell.UsesAccounts && listed.Contains(shell.Id))?.Id ?? wanted;
    }

    internal static string Missing(string shell) =>
        $"{WorkspaceStyle.ProfileLabel(shell)} is not available on this host. " +
        "Install it, or choose another shell in the new screen menu.";
}
