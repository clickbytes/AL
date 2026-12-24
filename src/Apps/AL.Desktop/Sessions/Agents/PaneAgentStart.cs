using System.Data.Common;
using System.Runtime.InteropServices;
using AL.Session.Contracts;

namespace AL.Desktop;

internal enum PaneAgentView { Shown, Hidden, Ended }

/// <summary>An empty restored pane that asks for its agent.</summary>
internal interface IRestoredAgentPane
{
    bool Closing { get; }
    bool Connected { get; }
    Guid Generation { get; }
    /// <summary>The pane that asked is still the same one and shows no terminal.</summary>
    bool Empty { get; }
    void Say(string message, NoticeSeverity severity);
    Task<IReadOnlyList<SessionProfile>?> ReadSessionProfilesAsync();
    /// <summary>Starts the agent and leaves it running, or reports why not.</summary>
    Task<SessionInfo?> CreateAsync(Guid account, Guid generation, Func<bool> current,
        Func<SessionController, Task<SessionInfo?>> create, Action<string> refused);
    /// <summary>Shows the session. The pane is empty again when the agent has already ended.</summary>
    Task<PaneAgentView> ShowAsync(Guid session, Guid generation);
    /// <inheritdoc cref="IAgentStartWindow.ProposedFolderAsync"/>
    Task<string?> ProposedFolderAsync() => Task.FromResult<string?>(null);
    /// <inheritdoc cref="IAgentStartWindow.StartedAsync"/>
    Task StartedAsync(Guid run) => Task.CompletedTask;
}

/// <summary>One start in one restored pane, bound to the pane and host that were current when it was asked for.</summary>
internal sealed class PaneAgentStart(IRestoredAgentPane pane) : IAgentStartWindow
{
    private const string Changed = "The saved pane or its session host changed. Nothing was started.";
    internal const string Ended = "The agent ended. Its pane can start it again.";
    private const string Hidden = "The agent started, but this pane could not show it. Select it in the session list, " +
        "or open it from Overview in the main window.";

    private readonly Guid generation = pane.Generation;
    private bool created;

    public bool Current => SameHost && (created || pane.Empty);
    private bool SameHost => !pane.Closing && pane.Connected && pane.Generation == generation;

    /// <summary>
    /// Starts the saved account's agent when the user asks. A missing account stops it, and no other account is used.
    /// </summary>
    internal async Task RunAsync(Guid account, AgentStartMode mode, AgentStartFlow flow,
        Func<IAgentStartWindow, IAgentStartSteps> steps, Func<Guid, Task<string?>> accountRefusal,
        Func<Task<string?>> savedFolder)
    {
        if (!Current) return;
        var refusal = await accountRefusal(account);
        if (!Current) { ReportChange(); return; }
        if (refusal is not null)
        {
            pane.Say(refusal, NoticeSeverity.Warning);
            return;
        }
        string? folder;
        try { folder = await savedFolder(); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException
            or DbException or NotSupportedException or COMException)
        {
            if (!pane.Closing) pane.Say("Cannot read recovery settings. Review or clear them in the main window.", NoticeSeverity.Failure);
            return;
        }
        if (!Current) { ReportChange(); return; }
        // A folder that is gone is asked for again. The account is never replaced.
        var launch = new AgentLaunch(account, mode,
            Folder: folder is not null && RecoveryFolder.IsAvailable(folder) ? folder : null);
        if (await flow.StartAgentAsync(launch, steps(this)) is null && !created && !Current) ReportChange();
    }

    private void ReportChange()
    {
        if (!pane.Closing) pane.Say(Changed, NoticeSeverity.Warning);
    }

    public void Say(string message, NoticeSeverity severity) => pane.Say(message, severity);
    public Task<IReadOnlyList<SessionProfile>?> ReadSessionProfilesAsync() => pane.ReadSessionProfilesAsync();
    // The pane is empty, so there is no current terminal to take a folder from.
    public Task<string?> KnownFolderAsync() => Task.FromResult<string?>(null);
    public Task<string?> ProposedFolderAsync() => pane.ProposedFolderAsync();
    public Task StartedAsync(Guid run) => pane.StartedAsync(run);

    public async Task<SessionInfo?> LaunchAsync(Guid account,
        Func<SessionController, (int, int), Task<SessionInfo?>> create)
    {
        string? refusal = null;
        var started = await pane.CreateAsync(account, generation, () => Current, owner => create(owner, (80, 24)),
            message => refusal = message);
        if (started is null)
        {
            if (!pane.Closing) pane.Say(refusal ?? Changed, NoticeSeverity.Warning);
            return null;
        }
        var fits = Current;
        created = true;
        var view = fits ? await pane.ShowAsync(started.Id, generation) : PaneAgentView.Hidden;
        if (view == PaneAgentView.Shown) return started;
        if (!pane.Closing) pane.Say(view == PaneAgentView.Ended ? AgentEndText.Refused : Hidden, NoticeSeverity.Warning);
        return null;
    }
}
