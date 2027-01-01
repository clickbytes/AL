using AL.Desktop;
using AL.Session.Contracts;
using static Same;

internal static class WorkspaceTabsChecks
{
    internal static void Run()
    {
        var tabs = new WorkspaceTabs();
        var firstTab = new SessionInfo(Guid.NewGuid(), "cmd", 11, 0, 1, true, false);
        var secondTab = firstTab with { Id = Guid.NewGuid(), ProcessId = 12 };
        tabs.Sync([firstTab, secondTab], firstTab.Id);
        var firstView = tabs.Views.Single();
        Equal(firstTab.Id, firstView.SessionId);
        Equal(false, firstView.ViewId == firstView.SessionId);
        tabs.Sync([firstTab, secondTab], secondTab.Id);
        var secondView = tabs.FindSession(secondTab.Id)!;
        tabs.Sync([secondTab, firstTab], firstTab.Id);
        Equal(true, tabs.Views.SequenceEqual([firstView, secondView]));
        Equal(secondView, tabs.AdjacentView(firstView.ViewId, -1));
        Equal(firstView, tabs.AdjacentView(secondView.ViewId, 1));
        Equal<WorkspaceTab?>(null, tabs.RemoveView(firstTab.Id));
        Equal(secondView, tabs.RemoveView(firstView.ViewId));
        Equal(secondView, tabs.FindView(secondView.ViewId));
        tabs.Sync([firstTab, secondTab], secondTab.Id);
        Equal(secondView, tabs.Views.Single());
        var otherWindow = new WorkspaceTabs();
        otherWindow.Sync([secondTab], secondTab.Id);
        var otherView = otherWindow.Views.Single();
        Equal(secondView.SessionId, otherView.SessionId);
        Equal(false, secondView.ViewId == otherView.ViewId);
        Equal<WorkspaceTab?>(null, tabs.RemoveView(otherView.ViewId));
        Equal(secondView, tabs.Views.Single());
        tabs.Sync([], null);
        Equal<WorkspaceTab?>(null, tabs.AdjacentView(null, 1));
        Equal(otherView, otherWindow.Views.Single());
        tabs.Sync([secondTab], secondTab.Id);
        Equal(false, secondView.ViewId == tabs.Views.Single().ViewId);
        Equal("pwsh", WorkspaceTabs.Preferred(["cmd", "pwsh", "powershell"]));
        Equal("cmd", WorkspaceTabs.Preferred(["cmd"]));
        Equal<string?>(null, WorkspaceTabs.Preferred([]));
        Equal("bash", WorkspaceTabs.Preferred(["bash", "pwsh"]));
        var command = new WorkspaceCommand("Toggle session overview", "", () => Task.CompletedTask);
        Equal(true, command.Matches("OVER  sess"));
        Equal(false, command.Matches("session end"));
    }
}
