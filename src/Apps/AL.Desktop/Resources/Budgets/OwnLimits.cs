using AL.Session.Contracts;
using AL.Workspaces;

namespace AL.Desktop;

/// <summary>Who chose the limits that a terminal started with.</summary>
internal enum LimitOrigin
{
    /// <summary>A shell or a tool. It starts without limits.</summary>
    None,
    /// <summary>An agent account. The host starts its terminals with the agent limits.</summary>
    Agent,
    /// <summary>An extension. The host refuses anything above what its package declares.</summary>
    Extension
}

/// <summary>
/// What a budget may do to the CPU limit of a terminal. An agent or extension terminal starts with a limit of its
/// own, which a budget replaces only with a value that somebody saved.
/// </summary>
internal static class OwnLimits
{
    // The host names an extension terminal after the capability of its package. An unknown name counts as one of
    // those: a removal that such a terminal refuses would undo the whole budget.
    private static readonly HashSet<string> Unlimited = new(StringComparer.Ordinal)
    {
        KnownShells.Custom, "ssh",
        // The tools that CliDiscovery knows.
        "codex", "claude", "gemini", "qwen", "copilot", "opencode", "aider", "git", "python", "generic"
    };

    internal static LimitOrigin Of(string shell, bool hasAccount) => hasAccount ? LimitOrigin.Agent
        : KnownShells.Find(shell) is not null || Unlimited.Contains(shell) ? LimitOrigin.None : LimitOrigin.Extension;

    internal static LimitOrigin Of(BudgetTarget target, WorkspaceSessionLink terminal, Func<Guid, bool> hasAccount) =>
        target.Members.GetValueOrDefault(terminal) is { } member
            ? Of(member.Shell, hasAccount(terminal.SessionId)) : LimitOrigin.None;

    /// <summary>What the last list of the host says about accounts.</summary>
    internal static bool Reported(Guid session) => AgentSessionProfiles.Shared.Find(session) is not null;

    /// <summary>Whether a budget leaves the terminal alone, because nothing sets a limit for it.</summary>
    internal static bool Keeps(LimitOrigin origin, int? planned) => planned is null && origin != LimitOrigin.None;

    /// <summary>
    /// The value to write where something sets one. The host does not say what a package declared, so a budget only
    /// lowers the limit of an extension terminal: the limit in force is never above the declared one.
    /// </summary>
    internal static int? Write(LimitOrigin origin, int? planned, int? current) =>
        origin == LimitOrigin.Extension && planned > current ? current : planned;

    /// <summary>The part of a plan that Apply writes, with the values that it writes.</summary>
    internal static CpuAllocation[] Written(BudgetTarget target, CpuAllocation[] plan,
        IReadOnlyDictionary<WorkspaceSessionLink, int?> current, Func<Guid, bool> hasAccount) =>
    [
        .. from allocation in plan
           let origin = Of(target, allocation.Terminal, hasAccount)
           where !Keeps(origin, allocation.BasisPoints)
           let value = Write(origin, allocation.BasisPoints, current.GetValueOrDefault(allocation.Terminal))
           select allocation with { BasisPoints = value }
    ];

    /// <summary>Empty when no terminal is left alone.</summary>
    internal static string Kept(int count) => count switch
    {
        0 => "",
        1 => "1 terminal keeps its own limit",
        _ => $"{count} terminals keep their own limit"
    };
}
