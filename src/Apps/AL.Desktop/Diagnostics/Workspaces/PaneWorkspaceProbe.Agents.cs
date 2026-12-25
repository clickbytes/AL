using AL.Agents;
using AL.Discovery;
using AL.Session.Client;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace AL.Desktop;

internal static partial class PaneWorkspaceProbe
{
    // A restored agent pane starts a substitute CLI on a temporary account. No real tool or account is involved.
    private static async Task<string> CheckAgentPaneAsync(SessionClient client, CancellationToken token)
    {
        var root = Directory.CreateTempSubdirectory("al-pane-agent-").FullName;
        try
        {
            var work = Directory.CreateDirectory(Path.Combine(root, "work")).FullName;
            var account = Directory.CreateDirectory(Path.Combine(root, "account")).FullName;
            // cmd ignores the adapter's arguments and stays open, so it stands in for the agent.
            var tool = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "tools")).FullName, "claude.exe");
            File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), tool);
            var store = AgentProfileStore.OpenDefault();
            var profile = store.Attach("Probe", "claude", account);

            var saved = new WorkspacePaneSnapshot(Guid.NewGuid(), "generic",
                Session: new(Guid.NewGuid(), Guid.NewGuid()), AgentProfileId: profile.Id);
            var tab = new WorkspaceTabSnapshot(Guid.NewGuid(), saved.Id, saved);
            var snapshot = new WorkspaceSnapshot(new(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, "Agent pane",
                    WorkspaceSnapshotKind.Named, WorkspaceSnapshot.CurrentSchemaVersion),
                [new(Guid.NewGuid(), WorkspaceWindowMode.Normal, TerminalTheme.Carbon.Name, tab.Id, [tab])]);
            var window = PaneWorkspaceWindow.OpenRestored(snapshot);
            var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            window.Closed += (_, _) => closed.TrySetResult();
            var dialogs = new ProbeAgentDialogs(tool, work);
            window.AgentDialogs = dialogs;
            window.AgentLookup = adapter => AgentExecutables.ForAdapter(adapter, tool);
            try
            {
                bool Ready() => Panes(window).Count == 1 &&
                    Control<Button>(window, "Start saved profile").IsEffectivelyEnabled;
                await WaitAsync(Ready, "restored agent pane", token);
                Require((await client.ListAsync(token)).Length == 0, "a restored agent pane starts nothing on its own");

                dialogs.Cancels = true;
                Click(Control<Button>(window, "Start saved profile"));
                await WaitAsync(() => dialogs.Reviews == 1 && Ready(), "cancelled agent review", token);
                Require((await client.ListAsync(token)).Length == 0, "a cancelled review starts no agent");

                dialogs.Cancels = false;
                Click(Control<Button>(window, "Start saved profile"));
                await WaitAsync(() => Ready() && Panes(window).Single() is { Terminal.CanWrite: true } view &&
                    view.Controller.Frame is { } frame && frame.Runs.Any(run => run.Text.Contains('>')),
                    "agent appears in the restored pane", token, () => Describe(window));
                var pane = Panes(window).Single();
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
                await WaitAsync(() => Ready() && Panes(window).Single() != pane && AgentEnded(window) &&
                    Panes(window).Single().Controller.Current is null, "an ended agent keeps its pane with the bar", token);
                Require(!closed.Task.IsCompleted, "an ended agent keeps the window open");
                Click(Panes(window).Single().GetVisualDescendants().OfType<Button>().Single(button => button.Name == "EndedNewConversation"));
                await WaitAsync(() => Ready() && Panes(window).Single() is { Terminal.CanWrite: true } view &&
                    view.Controller.Frame is { } frame && frame.Runs.Any(run => run.Text.Contains('>')),
                    "a new conversation in the same pane", token, () => Describe(window));
                Require((await client.ListAsync(token)).Count(session => !session.Exited) == 1, "one agent after the restart");

                // A tool that ends at once can be gone before its pane attaches.
                await Panes(window).Single().Terminal.DispatchInputAsync("exit\r");
                await WaitAsync(() => Ready() && AgentEnded(window), "the second agent ended", token);
                var brief = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "brief")).FullName, "claude.exe");
                File.Copy(Path.Combine(Environment.SystemDirectory, "hostname.exe"), brief);
                window.AgentLookup = adapter => AgentExecutables.ForAdapter(adapter, brief);
                dialogs.Tool = brief;
                var reviews = dialogs.Reviews;
                var previous = Panes(window).Single();
                Click(Control<Button>(window, "Start saved profile"));
                await WaitAsync(() => Ready() && dialogs.Reviews == reviews + 1 && Panes(window).Single() != previous &&
                    Panes(window).Single().EndedText == EndedPaneRule.AgentRefused,
                    "an agent that ends at once leaves the pane with its bar", token, () => Describe(window));
                Require(window.Notices.History.All(notice => notice.Text != "The terminal has ended."),
                    "an agent that ends during its start raises no failure");
                window.AgentLookup = adapter => AgentExecutables.ForAdapter(adapter, tool);
                dialogs.Tool = tool;
                Click(Control<Button>(window, "Start saved profile"));
                await WaitAsync(() => Ready() && Panes(window).Single() is { Terminal.CanWrite: true },
                    "the pane starts again after an agent that ended at once", token, () => Describe(window));
            }
            finally
            {
                using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(60));
                window.Close();
                await closed.Task.WaitAsync(cleanup.Token);
                foreach (var session in await client.ListAsync(cleanup.Token))
                {
                    var attached = await client.AttachAsync(session.Id, cleanup.Token);
                    var writer = attached.CanWrite ? attached : await client.TakeAsync(attached.Id, attached.Epoch, cleanup.Token);
                    await client.CloseAsync(writer.Id, writer.Epoch, cleanup.Token);
                }
                store.Remove(profile);
            }
            Require((await client.ListAsync(token)).Length == 0, "agent pane stage leaves no session");
        }
        catch
        {
            Console.Error.WriteLine("Agent pane probe folder kept: " + root);
            throw;
        }
        await DeleteAsync(root, token);
        return "agent_pane=restored cancel=true account=saved folder=picked ended=pane_kept restart=true brief=true";
    }

    private static bool AgentEnded(PaneWorkspaceWindow window) => Panes(window).Single().EndedText is not null;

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
