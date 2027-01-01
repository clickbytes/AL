using AL.Desktop;
using AL.Workspaces;
using static SubstituteWindow;

/// <summary>Removing from a project asks nothing and offers Undo. The host limit leads to the terminals that hold it.</summary>
internal static class CloseRuleProjectViewChecks
{
    internal static void Run()
    {
        PaneHost.InUiContext(() =>
        {
            ProjectsAndLimit();
        });
        Console.WriteLine("PASS close rule: projects offer Undo and the session limit shows the background terminals");
    }

    // Removing from a project asks nothing and offers Undo. The host limit leads to the terminals that hold it.
    private static void ProjectsAndLimit()
    {
        using var open = new SubstituteWindow();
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
