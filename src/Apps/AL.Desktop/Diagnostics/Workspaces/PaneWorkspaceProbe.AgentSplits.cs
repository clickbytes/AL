using AL.Agents;
using AL.Discovery;
using AL.Session.Client;
using AL.Session.Contracts;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace AL.Desktop;

internal static partial class PaneWorkspaceProbe
{
    // The menu of a split button starts a substitute CLI beside a shell of the main window.
    private static async Task<string> CheckAgentSplitAsync(SessionClient client, CancellationToken token)
    {
        var root = Directory.CreateTempSubdirectory("al-agent-split-").FullName;
        try
        {
            var work = Directory.CreateDirectory(Path.Combine(root, "work")).FullName;
            var account = Directory.CreateDirectory(Path.Combine(root, "account")).FullName;
            var tool = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "tools")).FullName, "claude.exe");
            File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), tool);
            var store = AgentProfileStore.OpenDefault();
            var profile = store.Attach("Split probe", "claude", account);
            var dialogs = new ProbeAgentDialogs(tool, work);
            var window = new TerminalWindow(diagnostic: true)
            {
                ShowInTaskbar = false, StartDialogs = dialogs,
                StartLookup = adapter => AgentExecutables.ForAdapter(adapter, tool)
            };
            var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            window.Closed += (_, _) => closed.TrySetResult();
            window.Show();
            try
            {
                await window.Controller.StartAsync();
                Require(await AgentAccounts.Shared.ReloadAsync(), "accounts are read");
                var start = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "WelcomeNewTerminal");
                await WaitAsync(() => start.IsEffectivelyEnabled && start.IsEffectivelyVisible, "a shell can start", token);
                Click(start);
                await WaitAsync(() => window.Controller.Current is { Exited: false, CanWrite: true } &&
                    window.Controller.Frame is not null, "the shell to split", token);
                var shell = window.Controller.Current!;

                // Cancelling leaves the screen as it was.
                dialogs.Cancels = true;
                ChooseSplit(window, "Split right");
                await WaitAsync(() => dialogs.Reviews == 1 && !window.StartingAgent, "cancelled split", token);
                Require(Panes(window).Count == 0 && (await client.ListAsync(token)).Length == 1, "a cancelled split starts nothing");

                dialogs.Cancels = false;
                ChooseSplit(window, "Split right");
                await WaitAsync(() => !window.StartingAgent && Panes(window).SingleOrDefault() is { Terminal.CanWrite: true } view &&
                    view.Controller.Frame is { } frame && frame.Runs.Any(run => run.Text.Contains('>')),
                    "the agent beside the shell", token, () => $"{window.Controller.Message} {Describe(window)}");
                var pane = Panes(window).Single();
                var agent = pane.Controller.Current!;
                Require(agent.Id != shell.Id && (await client.SendAsync(new ListSessionProfiles(), token)).Single() ==
                    new SessionProfile(agent.Id, profile.Id), "the new pane uses the chosen account");
                Require(pane.TranslatePoint(default, window) is { } right &&
                    window.Terminal.TranslatePoint(default, window) is { } left && right.X > left.X, "the agent is on the right");
                await pane.Terminal.DispatchInputAsync(
                    $"if \"%CLAUDE_CONFIG_DIR%\"==\"{account}\" if \"%CD%\"==\"{work}\" echo AL-SPLIT-AGENT\r");
                await WaitAsync(() => ContainsLine(pane.Controller.Frame, "AL-SPLIT-AGENT"),
                    "the agent has the account folder and working folder", token);

                // Another pane becomes active while the question is open, so there is no pane to split any more.
                dialogs.OnReview = () => Press(pane.Terminal, Key.Left, KeyModifiers.Control | KeyModifiers.Alt);
                Require(await window.SplitWithAgentAsync(profile.Id, WorkspaceAxis.Vertical) is null && dialogs.Reviews == 3,
                    "a changed screen is refused after the question");
                Require(Panes(window).Count == 1 && (await client.ListAsync(token)).Length == 2, "a changed screen starts nothing");
            }
            finally
            {
                using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                window.Close();
                await closed.Task.WaitAsync(cleanup.Token);
                foreach (var session in await client.ListAsync(cleanup.Token))
                {
                    var attached = await client.AttachAsync(session.Id, cleanup.Token);
                    var writer = attached.CanWrite ? attached : await client.TakeAsync(attached.Id, attached.Epoch, cleanup.Token);
                    await client.CloseAsync(writer.Id, writer.Epoch, cleanup.Token);
                }
                store.Detach(profile);
                await AgentAccounts.Shared.ReloadAsync();
            }
        }
        catch
        {
            Console.Error.WriteLine("Agent split probe folder kept: " + root);
            throw;
        }
        await DeleteAsync(root, token);
        return "agent_split=right cancel=true account=saved changed_screen=refused";
    }

    // Opens the menu of a split button of the active pane and chooses the account.
    private static void ChooseSplit(TerminalWindow window, string direction)
    {
        var headers = window.GetVisualDescendants().OfType<PaneHeader>().Where(header => header.IsEffectivelyVisible).ToArray();
        var button = headers.SelectMany(header => header.GetVisualDescendants().OfType<Button>())
            .FirstOrDefault(candidate => AutomationProperties.GetName(candidate) == direction && candidate.IsEffectivelyVisible) ??
            throw new InvalidOperationException($"No visible {direction} button in {headers.Length} headers: " +
                string.Join(", ", headers.Select(header => header.Bounds.Width)));
        button.RaiseEvent(new ContextRequestedEventArgs());
        var menu = (MenuFlyout)FlyoutBase.GetAttachedFlyout(button)!;
        var entries = menu.Items.OfType<MenuItem>().ToArray();
        var item = entries.FirstOrDefault(entry =>
            AutomationProperties.GetName(entry) == $"{direction} with Claude Code · Split probe") ??
            throw new InvalidOperationException("The split menu misses the account: " +
                string.Join(" | ", entries.Select(entry => AutomationProperties.GetName(entry) ?? entry.Header)));
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        menu.Hide();
    }
}
