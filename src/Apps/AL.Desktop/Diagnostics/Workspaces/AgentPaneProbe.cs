using AL.Agents;
using AL.Discovery;
using AL.Session.Client;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Controls;
using Avalonia.Interactivity;
using static AL.Desktop.ProbeSteps;

namespace AL.Desktop;

/// <summary>
/// Agent panes start a substitute CLI on a temporary account. No real tool or account is involved.
/// </summary>
internal static partial class AgentPaneProbe
{
    internal static async Task<string> CheckRestoredAsync(SessionClient client, CancellationToken token)
    {
        var root = Directory.CreateTempSubdirectory("al-pane-agent-").FullName;
        try
        {
            var work = Directory.CreateDirectory(Path.Combine(root, "work")).FullName;
            var account = Directory.CreateDirectory(Path.Combine(root, "account")).FullName;
            // cmd ignores the adapter's arguments and stays open, so it stands in for the agent.
            var tool = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "tools")).FullName, "claude.exe");
            File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), tool);
            var brief = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "brief")).FullName, "claude.exe");
            File.Copy(Path.Combine(Environment.SystemDirectory, "hostname.exe"), brief);
            var store = AgentProfileStore.OpenDefault();
            var profile = store.Attach("Probe", "claude", account);
            var dialogs = new ProbeAgentDialogs(tool, work);
            var window = await OpenAgentPaneAsync(client.Generation, profile.Id);
            window.StartDialogs = dialogs;
            window.StartLookup = adapter => AgentExecutables.ForAdapter(adapter, tool);
            try
            {
                WorkspacePaneView Pane() => Panes(window).Single();
                bool Idle() => Panes(window).Count == 1 && !window.StartingAgent;
                // The agent has printed its prompt and this window may type.
                bool Running() => Idle() && Pane() is { Terminal.CanWrite: true } view &&
                    view.Controller.Frame is { } frame && frame.Runs.Any(run => run.Text.Contains('>'));
                bool Ended() => Idle() && Pane().EndedText is not null;
                void Choose(string item) => Pane().ContextMenu!.Items.OfType<MenuItem>()
                    .Single(entry => Equals(entry.Header, item)).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                void Press(string button) => Click(Named<Button>(Pane(), button));

                await WaitAsync(Idle, "restored agent pane", token);
                Require((await client.ListAsync(token)).Length == 0, "a restored agent pane starts nothing on its own");

                dialogs.Cancels = true;
                Choose("New conversation");
                await WaitAsync(() => dialogs.Reviews == 1 && Idle() &&
                    window.Notices.History.Any(notice => notice.Text == "Agent launch cancelled."),
                    "cancelled agent review", token);
                Require((await client.ListAsync(token)).Length == 0, "a cancelled review starts no agent");

                dialogs.Cancels = false;
                Choose("New conversation");
                await WaitAsync(Running, "agent appears in the restored pane", token, () => Describe(window));
                var pane = Pane();
                var sessions = await client.ListAsync(token);
                Require(sessions.Length == 1 && sessions[0] is { Exited: false, ProcessId: > 0 } &&
                    pane.Controller.Current?.Id == sessions[0].Id, "the pane shows the one session it started");
                var owners = await client.SendAsync(new ListSessionProfiles(), token);
                Require(owners.Single() == new SessionProfile(sessions[0].Id, profile.Id), "the saved account is used");

                await pane.Terminal.DispatchInputAsync(
                    $"if \"%CLAUDE_CONFIG_DIR%\"==\"{account}\" if \"%CD%\"==\"{work}\" echo AL-PANE-AGENT\r");
                await WaitAsync(() => ContainsLine(pane.Controller.Frame, "AL-PANE-AGENT"),
                    "the agent has the account folder and working folder", token);

                await pane.Terminal.DispatchInputAsync("exit\r");
                await WaitAsync(() => Ended() && Pane() != pane && Pane().Controller.Current is null,
                    "an ended agent keeps its pane with the bar", token, () => Describe(window));
                Require(window.IsVisible, "an ended agent keeps the window open");
                Press("EndedNewConversation");
                await WaitAsync(Running, "a new conversation in the same pane", token, () => Describe(window));
                Require((await client.ListAsync(token)).Count(session => !session.Exited) == 1, "one agent after the restart");

                // A tool that ends at once can be gone before its pane attaches.
                await Pane().Terminal.DispatchInputAsync("exit\r");
                await WaitAsync(Ended, "the second agent ended", token);
                window.StartLookup = adapter => AgentExecutables.ForAdapter(adapter, brief);
                dialogs.Tool = brief;
                var reviews = dialogs.Reviews;
                var previous = Pane();
                Press("EndedNewConversation");
                await WaitAsync(() => Ended() && dialogs.Reviews == reviews + 1 && Pane() != previous &&
                    Pane().EndedText == EndedPaneRule.AgentRefused,
                    "an agent that ends at once leaves the pane with its bar", token,
                    () => $"{Describe(window)} bar={Panes(window).FirstOrDefault()?.EndedText}");
                Require(window.Notices.History.All(notice => notice.Text != "The terminal has ended."),
                    "an agent that ends during its start raises no failure");
                window.StartLookup = adapter => AgentExecutables.ForAdapter(adapter, tool);
                dialogs.Tool = tool;
                Press("EndedNewConversation");
                await WaitAsync(Running, "the pane starts again after an agent that ended at once", token,
                    () => Describe(window));
            }
            finally
            {
                await CloseAsync(window, "agent pane checks");
                await CleanupAsync(client);
                store.Remove(profile);
            }
        }
        catch
        {
            Console.Error.WriteLine("Agent pane probe folder kept: " + root);
            throw;
        }
        await DeleteAsync(root, token);
        return "agent_pane=restored cancel=true account=saved folder=picked ended=pane_kept restart=true brief=true";
    }

    // The saved terminal belonged to another host, so the pane comes back without one.
    private static Task<TerminalWindow> OpenAgentPaneAsync(Guid generation, Guid account)
    {
        var saved = new WorkspacePaneSnapshot(Guid.NewGuid(), "generic",
            Session: new(Guid.NewGuid(), Guid.NewGuid()), AgentProfileId: account);
        var tab = new WorkspaceTabSnapshot(Guid.NewGuid(), saved.Id, saved);
        var snapshot = new WorkspaceSnapshot(new(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, "Agent pane",
                WorkspaceSnapshotKind.Named, WorkspaceSnapshot.CurrentSchemaVersion),
            [new(Guid.NewGuid(), WorkspaceWindowMode.Normal, TerminalTheme.Carbon.Name, tab.Id, [tab])]);
        var plans = WorkspaceRestorePlanner.Plan(snapshot, new HashSet<string> { "generic" },
            new HashSet<string> { TerminalTheme.Carbon.Name },
            new WorkspaceOwnerInventory(generation, new HashSet<Guid>(), new HashSet<Guid>()));
        return TerminalWindow.OpenRestoredMainWindowAsync(snapshot.Windows.Single(), plans,
            new WorkspaceContext(snapshot.Info.WorkspaceId));
    }

    // A closed process can release its working directory a moment later.
    private static async Task DeleteAsync(string folder, CancellationToken token)
    {
        while (true)
        {
            try
            {
                Directory.Delete(folder, recursive: true);
                return;
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(100, token);
            }
        }
    }

    private sealed class ProbeAgentDialogs(string tool, string folder) : IAgentStartDialogs
    {
        internal string Tool { get; set; } = tool;
        internal bool Cancels;
        internal int Reviews;
        internal Func<Task>? OnReview;

        public Task<bool> ConfirmAsync(string title, string message, string action) => Task.FromResult(false);
        public Task<CliCandidate?> PickExecutableAsync() => Task.FromResult<CliCandidate?>(null);
        public Task<string?> PickFolderAsync(string title, string? proposed = null) => Task.FromResult<string?>(folder);

        public async Task<string?> ReviewAsync(CliApprovalSnapshot snapshot, string directory)
        {
            Reviews++;
            if (OnReview is { } during) await during();
            // Only the substitute may ever be started.
            var substitute = string.Equals(snapshot.Candidate.FullPath, Tool, StringComparison.OrdinalIgnoreCase);
            return Cancels || !substitute ? null : directory;
        }
    }
}
