using AL.Desktop;
using AL.Session.Client;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

internal static partial class CloseRuleViewChecks
{
    private static void BackgroundTerminalsEndTogether()
    {
        using var open = new Open();
        var free = open.Terminals.Add(idle: false);
        var controlled = open.Terminals.Add(idle: false);
        open.Terminals.GiveToAnotherWindow(controlled.Id);
        open.Wait(open.Window.Controller.RefreshListAsync());
        var end = () => (Task)typeof(TerminalWindow).GetMethod("EndBackgroundTerminalsAsync", Members)!
            .Invoke(open.Window, null)!;

        var run = open.Question(end, "End 2 terminals in background?");
        open.Press(Key.Escape, PhysicalKey.Escape);
        open.Finish(run);
        Require(open.Terminals.Running(free.Id) && !open.Terminals.AskedToEnd(free.Id), "Cancel ended a terminal.");

        run = open.Question(end, "End 2 terminals in background?");
        open.Answer("End terminals");
        open.Finish(run);
        Require(!open.Terminals.Running(free.Id) && open.Terminals.Running(controlled.Id) &&
            open.Said("another window controls it."), "A controlled terminal was not skipped and named.");
    }

    private static void LastWindowSaysWhatKeepsRunning()
    {
        var preferences = DesktopPreferencesStore.Open();
        preferences.Update(current => current with { SilenceRunningNotice = false });
        try
        {
            var open = new Open();
            var terminal = open.Terminals.Add(idle: true);
            open.Show(terminal);
            open.Window.ClosesAsLastWindow = () => true;
            open.Window.Close();
            open.Until(() => open.Asking, "The last window closed without saying what keeps running.");
            Require(AlDialogHost.For(open.Window).Title == "Close window?" && open.Dialog.GetVisualDescendants()
                .OfType<TextBlock>().Any(label => label.Text == "1 terminal keeps running. Open AL to return to it."),
                "The notice of the last window has another text.");
            open.Press(Key.Escape, PhysicalKey.Escape);
            Dispatcher.UIThread.RunJobs();
            Require(open.Window.IsVisible, "Cancel closed the window.");

            open.Window.Close();
            open.Until(() => open.Asking, "The notice did not come again.");
            open.Dialog.GetVisualDescendants().OfType<CheckBox>().Single().IsChecked = true;
            open.Answer("Close window");
            open.Until(() => !open.Window.IsVisible, "Close window left the window open.");
            Require(open.Terminals.Running(terminal.Id) && !open.Terminals.AskedToEnd(terminal.Id),
                "Closing the window ended a terminal.");
            Require(preferences.ReadForStart().Preferences.SilenceRunningNotice, "Do not show again was not saved.");
            open.Dispose();

            using var silenced = new Open();
            var other = silenced.Terminals.Add(idle: false);
            silenced.Show(other);
            silenced.Window.ClosesAsLastWindow = () => true;
            silenced.Window.Close();
            silenced.Until(() => !silenced.Window.IsVisible, "A silenced notice still held the window.");
            Require(silenced.Terminals.Running(other.Id), "Closing the window ended a terminal.");
        }
        finally { preferences.Update(current => current with { SilenceRunningNotice = false }); }
    }

    // Removing from a project asks nothing and offers Undo. The host limit leads to the terminals that hold it.
    private static void ProjectsAndLimit()
    {
        using var open = new Open();
        var window = open.Window;
        var workspace = window.Workspace.Id;
        var store = WorkspaceStorage.Projects();
        store.Create("Close checks");
        var project = store.Load().Projects.Single(item => item.Name == "Close checks").Id;
        store.Assign(workspace, project, "Close checks session");
        ProjectFolders.Save(project, Path.GetTempPath());
        var folder = ProjectFolders.Load()[project];
        open.Wait((Task)Invoke(window, "RefreshProjectsAsync")!);

        open.Wait((Task)Invoke(window, "RemoveSessionFromProjectAsync")!);
        Require(!open.Asking && !WorkspaceStorage.Projects().Load().Membership.ContainsKey(workspace),
            "Remove from project asked, or did not remove.");
        Undo("Session removed from the project.");
        Require(WorkspaceStorage.Projects().Load().Membership.GetValueOrDefault(workspace) == project,
            "Undo did not return the session to its project.");

        open.Wait(window.ChangeProjectFolderAsync(project, null));
        Require(!open.Asking && !ProjectFolders.Load().ContainsKey(project), "The project folder was not cleared.");
        Undo("Project folder cleared.");
        Require(ProjectFolders.Load().GetValueOrDefault(project) == folder, "Undo did not restore the project folder.");

        open.Terminals.AtSessionLimit = true;
        open.Wait((Task)Invoke(window, "NewScreenAsync", "cmd", null)!);
        Require(window.Notices.Current?.Action?.Label == "Show background terminals",
            "The session limit offers no way to the terminals in background.");

        void Undo(string text)
        {
            var notice = window.Notices.Current;
            Require(notice is { Severity: NoticeSeverity.Success, Action.Label: "Undo" } && notice.Text == text,
                $"No Undo for: {text} ({notice})");
            open.Wait(notice!.Action!.Run());
        }
    }
}
