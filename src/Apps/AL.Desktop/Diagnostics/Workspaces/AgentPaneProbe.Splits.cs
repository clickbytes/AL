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
using static AL.Desktop.ProbeSteps;

namespace AL.Desktop;

internal static partial class AgentPaneProbe
{
    // The menu of a split button starts a substitute CLI beside a shell of the main window.
    internal static async Task<string> CheckSplitAsync(SessionClient client, CancellationToken token)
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
                ShowInTaskbar = false, ShowsHomeWithoutScreen = true, StartDialogs = dialogs,
                StartLookup = adapter => AgentExecutables.ForAdapter(adapter, tool)
            };
            var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            window.Closed += (_, _) => closed.TrySetResult();
            window.Show();
            try
            {
                await window.Controller.StartAsync();
                Require(await window.Services.Accounts.ReloadAsync(), "accounts are read");
                Click(await HomeStartAsync(window, token));
                await WaitAsync(() => window.ActiveController.Current is { Exited: false, CanWrite: true } &&
                    window.ActiveController.Frame is not null, "the shell to split", token);
                var shell = window.ActiveController.Current!;
                var first = Panes(window).Single();

                // Cancelling leaves the screen as it was.
                dialogs.Cancels = true;
                await ChooseSplitAsync(window, "Split right", token);
                await WaitAsync(() => dialogs.Reviews == 1 && !window.StartingAgent, "cancelled split", token);
                Require(Panes(window).Count == 1 && (await client.ListAsync(token)).Length == 1, "a cancelled split starts nothing");

                dialogs.Cancels = false;
                await ChooseSplitAsync(window, "Split right", token);
                await WaitAsync(() => !window.StartingAgent &&
                    Panes(window).SingleOrDefault(view => view != first) is { Terminal.CanWrite: true } view &&
                    view.Controller.Frame is { } frame && frame.Runs.Any(run => run.Text.Contains('>')),
                    "the agent beside the shell", token, () => $"{window.ActiveController.Message} {Describe(window)}");
                var pane = Panes(window).Single(view => view != first);
                var agent = pane.Controller.Current!;
                Require(agent.Id != shell.Id && (await client.SendAsync(new ListSessionProfiles(), token)).Single() ==
                    new SessionProfile(agent.Id, profile.Id), "the new pane uses the chosen account");
                Require(pane.TranslatePoint(default, window) is { } right &&
                    first.TranslatePoint(default, window) is { } left && right.X > left.X, "the agent is on the right");
                await pane.Terminal.DispatchInputAsync(
                    $"if \"%CLAUDE_CONFIG_DIR%\"==\"{account}\" if \"%CD%\"==\"{work}\" echo AL-SPLIT-AGENT\r");
                await WaitAsync(() => ContainsLine(pane.Controller.Frame, "AL-SPLIT-AGENT"),
                    "the agent has the account folder and working folder", token);

                // The menu of a pane splits that pane, although another terminal has the focus. A real question
                // gives the focus back when it closes.
                await FocusAsync(first, token);
                dialogs.OnReview = () => AskAsync(window);
                ChooseFromPaneMenu(pane, "Split down");
                await WaitAsync(() => !window.StartingAgent && Panes(window).Count == 3 && Panes(window).Any(view =>
                    view != first && view != pane && view.Terminal.CanWrite && view.Controller.Frame is not null),
                    "the agent below the first one", token, () => $"{window.ActiveController.Message} {Describe(window)}");
                var below = Panes(window).Single(view => view != first && view != pane);
                Require(below.TranslatePoint(default, window) is { } lower && pane.TranslatePoint(default, window) is { } upper &&
                    lower.Y > upper.Y && Math.Abs(lower.X - upper.X) < 2, "the second agent is below the first one");

                // Another pane becomes active while the question is open, so there is no pane to split any more.
                dialogs.OnReview = () =>
                {
                    Press(below.Terminal, Key.Left, KeyModifiers.Alt);
                    return Task.CompletedTask;
                };
                Require(await window.SplitWithAgentAsync(profile.Id, WorkspaceAxis.Vertical) is null && dialogs.Reviews == 4,
                    "a changed screen is refused after the question");
                Require(Panes(window).Count == 3 && (await client.ListAsync(token)).Length == 3, "a changed screen starts nothing");

                dialogs.OnReview = null;
                Require(await window.SplitWithAgentAsync(profile.Id, WorkspaceAxis.Vertical) is { } last &&
                    (await client.SendAsync(new ListSessionProfiles(), token)).Contains(new SessionProfile(last.Id, profile.Id)) &&
                    Panes(window).Count == 4, "the fourth pane");
                Require(await window.SplitWithAgentAsync(profile.Id, WorkspaceAxis.Vertical) is null && dialogs.Reviews == 5 &&
                    (await client.ListAsync(token)).Length == 4, "a full screen is refused before any question");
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
                await window.Services.Accounts.ReloadAsync();
            }
        }
        catch
        {
            Console.Error.WriteLine("Agent split probe folder kept: " + root);
            throw;
        }
        await DeleteAsync(root, token);
        return "agent_split=right,down cancel=true account=saved question_focus=kept changed_screen=refused full_screen=refused";
    }

    private static async Task AskAsync(Window owner)
    {
        var question = new Window { Width = 200, Height = 100, ShowInTaskbar = false, Content = new Button { Content = "OK" } };
        question.Opened += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(question.Close);
        await question.ShowDialog(owner);
    }

    private static void ChooseFromPaneMenu(Pane pane, string direction)
    {
        var menu = pane.ContextMenu!;
        menu.Open(pane);
        menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, $"{direction} with agent"))
            .Items.OfType<MenuItem>()
            .Single(IsProbeAccount)
            .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        menu.Close();
    }

    private static bool IsProbeAccount(MenuItem item) =>
        AutomationProperties.GetName(item)?.StartsWith("Claude Code · Split probe — ", StringComparison.Ordinal) == true;

    // Opens the menu of a split button of the active pane and chooses the account. A new window has no visible button
    // before its first layout.
    private static async Task ChooseSplitAsync(TerminalWindow window, string direction, CancellationToken token)
    {
        PaneHeader[] Headers() => window.GetVisualDescendants().OfType<PaneHeader>()
            .Where(header => header.IsEffectivelyVisible).ToArray();
        Button? button = null;
        await WaitAsync(() => (button = Headers().SelectMany(header => header.GetVisualDescendants().OfType<Button>())
            .FirstOrDefault(candidate => AutomationProperties.GetName(candidate) == direction && candidate.IsEffectivelyVisible))
            is not null, $"a visible {direction} button", token,
            () => "header widths " + string.Join(", ", Headers().Select(header => header.Bounds.Width)));
        button!.RaiseEvent(new ContextRequestedEventArgs());
        var menu = (MenuFlyout)FlyoutBase.GetAttachedFlyout(button!)!;
        var entries = menu.Items.OfType<MenuItem>().ToArray();
        var item = entries.FirstOrDefault(IsProbeAccount) ??
            throw new InvalidOperationException("The split menu misses the account: " +
                string.Join(" | ", entries.Select(entry => AutomationProperties.GetName(entry) ?? entry.Header)));
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        menu.Hide();
    }
}
