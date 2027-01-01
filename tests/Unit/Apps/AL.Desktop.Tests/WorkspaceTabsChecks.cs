using AL.Desktop;
using static Same;

internal static class WorkspaceTabsChecks
{
    internal static void Run()
    {
        var tabs = new WorkspaceTabs();
        Guid first = Guid.NewGuid(), second = Guid.NewGuid();
        tabs.Add(first);
        tabs.Add(second);
        var firstView = tabs.FindView(first)!;
        var secondView = tabs.FindView(second)!;
        Equal(true, tabs.Views.SequenceEqual([firstView, secondView]));
        Equal(secondView, tabs.AdjacentView(first, -1));
        Equal(firstView, tabs.AdjacentView(second, 1));
        Equal<WorkspaceTab?>(null, tabs.RemoveView(Guid.NewGuid()));
        Equal(secondView, tabs.RemoveView(first));
        Equal(secondView, tabs.Views.Single());
        Equal<WorkspaceTab?>(null, tabs.RemoveView(second));
        Equal<WorkspaceTab?>(null, tabs.AdjacentView(null, 1));
        Equal("pwsh", WorkspaceTabs.Preferred(["cmd", "pwsh", "powershell"]));
        Equal("cmd", WorkspaceTabs.Preferred(["cmd"]));
        Equal<string?>(null, WorkspaceTabs.Preferred([]));
        Equal("bash", WorkspaceTabs.Preferred(["bash", "pwsh"]));
        var command = new WorkspaceCommand("Toggle session overview", "", () => Task.CompletedTask);
        Equal(true, command.Matches("OVER  sess"));
        Equal(false, command.Matches("session end"));
    }
}
