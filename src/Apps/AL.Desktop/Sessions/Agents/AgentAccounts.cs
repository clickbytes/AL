using AL.Agents;
using AL.Workspaces;
using AL.Commands;

namespace AL.Desktop;

/// <summary>
/// The saved accounts as the interface shows them, joined with the account of each live session.
/// All windows share it. UI thread only.
/// </summary>
internal sealed class AgentAccounts
{
    internal const string UnknownAccount = "Unknown account";

    private readonly AgentSessionProfiles sessions;
    private readonly Func<AgentProfileStore> open;
    private readonly AgentCatalog catalog;
    private long requested;

    internal AgentAccounts(AgentSessionProfiles sessions, Func<AgentProfileStore> open, AgentCatalog? catalog = null)
    {
        this.sessions = sessions;
        this.open = open;
        this.catalog = catalog ?? AgentCatalog.BuiltIn;
    }

    internal static AgentAccounts Shared => AppServices.Current.Accounts;

    internal IReadOnlyList<AgentProfile> Profiles { get; private set; } = [];

    /// <summary>Raised when a saved account or the account of a session changes.</summary>
    internal event Action? Changed;

    /// <summary>Raised with the agent ID when its program was approved without a start.</summary>
    internal event Action<string>? ProgramApproved;

    internal void AnnounceApproval(string adapterId) => ProgramApproved?.Invoke(adapterId);

    /// <summary>Follows the account of each live session while its set runs.</summary>
    internal void Connect()
    {
        sessions.Changed -= SessionsChanged;
        sessions.Changed += SessionsChanged;
    }

    internal void Disconnect() => sessions.Changed -= SessionsChanged;

    /// <summary>Returns null for a session that uses no saved account.</summary>
    internal string? LabelFor(Guid sessionId)
    {
        if (sessions.Find(sessionId) is not { } id) return null;
        return Profiles.FirstOrDefault(profile => profile.Id == id) is { } profile ? Label(profile) : UnknownAccount;
    }

    /// <summary>The account of a saved pane: that of its terminal, else the one the layout kept.</summary>
    internal string? LabelFor(WorkspacePaneSnapshot pane)
    {
        if (pane.Session is { } link && LabelFor(link.SessionId) is { } live) return live;
        if (pane.AgentProfileId is not { } id) return null;
        return Profiles.FirstOrDefault(profile => profile.Id == id) is { } profile ? Label(profile) : UnknownAccount;
    }

    internal string Label(AgentProfile profile) =>
        $"{catalog.Find(profile.AdapterId)?.DisplayName ?? profile.AdapterId} · {profile.Name}";

    /// <summary>The accounts that can have a start command.</summary>
    internal IReadOnlyList<AgentCommandProfile> CommandProfiles() => Profiles
        .Where(profile => catalog.Find(profile.AdapterId) is not null)
        .Select(profile => new AgentCommandProfile(profile.Id, profile.AdapterId,
            catalog.Find(profile.AdapterId)!.DisplayName, profile.Name))
        .ToArray();

    /// <summary>Reads the accounts again. A file that cannot be read keeps the previous list and returns false.</summary>
    internal async Task<bool> ReloadAsync()
    {
        var request = ++requested;
        IReadOnlyList<AgentProfile> read;
        try { read = await Task.Run(() => open().List()); }
        catch (Exception failure) when (Unreadable(failure))
        {
            UiFailureReporter.Record(failure, "Agent accounts");
            return false;
        }
        // A later request reads a newer file.
        if (request != requested || Profiles.SequenceEqual(read)) return true;
        Profiles = read;
        Changed?.Invoke();
        return true;
    }

    internal static bool Unreadable(Exception failure) => failure is IOException or UnauthorizedAccessException or
        InvalidDataException or NotSupportedException or InvalidOperationException;

    private void SessionsChanged()
    {
        Changed?.Invoke();
        // Another copy of AL may have added the account that the host reports.
        if (sessions.Values.Any(id => Profiles.All(profile => profile.Id != id))) _ = ReloadAsync();
    }
}
