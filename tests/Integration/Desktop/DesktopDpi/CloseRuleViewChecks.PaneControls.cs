using System.Reflection;
using AL.Desktop;
using AL.Session.Client;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

internal static partial class CloseRuleViewChecks
{
    private static void PaneWindow()
    {
        using (var open = new Panes(idle: true, count: 2))
        {
            foreach (var index in new[] { 0, 1 })
                foreach (var name in new[] { "Split right", "Split down", "Close pane" })
                {
                    var tip = ToolTip.GetTip(open.HeaderButton(index, name)) as string;
                    Require(tip?.StartsWith(name, StringComparison.Ordinal) == true &&
                        !tip.Contains("agent", StringComparison.Ordinal), $"The tooltip of {name} is wrong: {tip}");
                }
            open.Activate(0);
            open.HeaderButton(1, "Close pane").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            open.Until(() => open.Idle && open.Count == 1, "Close on the other header did not remove a pane.");
            Require(!open.Terminals.Running(open.Sessions[1]) && open.Terminals.Running(open.Sessions[0]),
                "Close on a header ended the terminal of another pane.");
        }

        using (var open = new Panes(idle: false, count: 2))
        {
            var (closed, kept) = (open.Sessions[1], open.Sessions[0]);
            open.Activate(1);
            open.Click("Close pane");
            open.Until(() => AlDialogHost.For(open.Window).IsOpen, "The pane window did not ask.");
            open.Answer("Cancel");
            open.Until(() => open.Idle, "Cancel did not end the action.");
            Require(open.Count == 2 && !open.Terminals.AskedToEnd(closed), "Cancel changed the pane window.");
            open.Click("Close pane");
            open.Until(() => AlDialogHost.For(open.Window).IsOpen, "The pane window did not ask again.");
            open.Answer("End terminal");
            open.Until(() => open.Idle && open.Count == 1, "End terminal did not remove the pane.");
            Require(!open.Terminals.Running(closed) && open.Terminals.Running(kept), "Another terminal was ended.");
            Require(open.CloseAndRead().SequenceEqual([kept]), "The saved layout of the pane window is wrong.");
        }

        using (var open = new Panes(idle: true, count: 1))
        {
            open.Click("Close pane");
            open.Until(() => !open.Window.IsVisible, "The last pane did not close the window.");
            Require(!open.Terminals.Running(open.Sessions[0]), "The idle terminal of the last pane did not end.");
            Require(open.Read().Count == 0, "The closed last pane came back with the saved layout.");
        }

        using (var open = new Panes(idle: false, count: 1))
        {
            open.Click("Move to background");
            open.Until(() => !open.Window.IsVisible, "The last pane did not leave the window.");
            Require(open.Terminals.Running(open.Sessions[0]) && !open.Terminals.AskedToEnd(open.Sessions[0]),
                "Move to background ended the terminal.");
        }
    }

    private sealed class Panes : Hosted<PaneWorkspaceWindow>
    {
        private readonly WorkspacePane[] leaves;

        internal Panes(bool idle, int count)
        {
            Window.OpenTerminalWindows = () => [];
            var directory = (SessionController)Member(Window, "directory");
            var terminals = Enumerable.Range(0, count).Select(_ => Terminals.Add(idle)).ToArray();
            Sessions = terminals.Select(terminal => terminal.Id).ToArray();
            SubstituteSessionHost.Replace(directory, OpenHost);
            Connected.Add(directory);
            Window.Show();
            Until(() => directory.Connected && (bool)Member(Window, "snapshotsReady") && Idle,
                "The pane window did not open.");
            leaves = Sessions.Select(id => new WorkspacePane(Guid.NewGuid(), id)).ToArray();
            WorkspaceNode root = count == 1 ? leaves[0]
                : new WorkspaceSplit(Guid.NewGuid(), WorkspaceAxis.Horizontal, 50, leaves[0], leaves[1]);
            if (!WorkspaceLayout.TryRestore(root, leaves[0].PaneId, out var layout))
                throw new InvalidOperationException("Invalid pane window fixture.");
            var views = (Dictionary<Guid, WorkspacePaneView>)Member(Window, "panes");
            views.Clear();
            typeof(PaneWorkspaceWindow).GetField("layout", Members)!.SetValue(Window, layout);
            Invoke(Window, "RefreshLayout");
            foreach (var leaf in leaves)
            {
                var controller = views[leaf.PaneId].Controller;
                Connect(controller);
                Wait(controller.AttachAsync(leaf.SessionId!.Value));
                Wait(controller.ClaimIfFreeAsync());
            }
            Wait(directory.RefreshListAsync());
        }

        internal override PaneWorkspaceWindow Window { get; } = new(null, TerminalTheme.Carbon);
        protected override NoticeLog Notices => Window.Notices;
        internal Guid[] Sessions { get; }
        internal bool Idle => !(bool)Member(Window, "operating");
        internal int Count => ((Dictionary<Guid, WorkspacePaneView>)Member(Window, "panes")).Count;

        internal void Activate(int index) => typeof(PaneWorkspaceWindow).GetMethod("Activate", Members, [typeof(Guid)])!
            .Invoke(Window, [leaves[index].PaneId]);

        internal Button HeaderButton(int index, string name)
        {
            VisualConsistencyChecks.Flush(Window);
            var view = ((Dictionary<Guid, WorkspacePaneView>)Member(Window, "panes"))[leaves[index].PaneId];
            return view.Header.GetVisualDescendants().OfType<Button>()
                .SingleOrDefault(button => AutomationProperties.GetName(button) == name)
                ?? throw new InvalidOperationException($"Pane header {index} has no button {name}.");
        }

        internal void Click(string caption)
        {
            // The buttons are off during an action, and a click that is raised here would be dropped.
            Until(() => Idle, $"The window was too busy for {caption}.");
            var tools = (Panel)Member(Window, "tools");
            tools.Children.OfType<Button>().Single(button => WorkspaceButtonStyle.GetCaption(button.Content) == caption)
                .RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
        }

        internal IReadOnlyList<Guid> Read() => SavedTerminals(Window.Workspace.Id);

        internal IReadOnlyList<Guid> CloseAndRead()
        {
            var closed = false;
            Window.Closed += (_, _) => closed = true;
            Window.Close();
            Until(() => closed, "The pane window did not close.");
            return Read();
        }
    }
}
