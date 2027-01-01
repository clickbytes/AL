using Avalonia.Controls;

namespace AL.Desktop;

internal sealed record ExplorerProjects(Func<Guid, Task> NewSession, Func<Guid, Task> Agents, Func<Guid, Task> SetFolder,
    Func<Guid, Task> ClearFolder, Func<Guid, bool> HasFolder, Func<Guid, Task> Rename, Func<Guid, Task> EditCpu,
    Func<Guid, Task> Delete);

internal sealed record ExplorerMembership(Func<ContextMenu> Menu, Func<bool> CanAssign, Func<bool> Assigned,
    Func<Task> Assign, Func<Task> Unassign);

internal sealed class ExplorerMenus(ExplorerProjects projects, ExplorerMembership sessions, Func<Guid, ContextMenu> screenMenu)
{
    internal static MenuItem Item(string label, Func<Task> action)
    {
        var item = new MenuItem { Header = label };
        item.Click += async (_, _) => await action();
        return item;
    }

    internal ContextMenu Create(OverviewNode node)
    {
        if (node.ProjectId is Guid project)
        {
            var clear = Item("Clear project folder", () => projects.ClearFolder(project));
            var projectMenu = new ContextMenu
            {
                Items = { Item("New session in project…", () => projects.NewSession(project)),
                    Item("Agents in project…", () => projects.Agents(project)),
                    Item("Set project folder…", () => projects.SetFolder(project)), clear,
                    Item("Rename project…", () => projects.Rename(project)),
                    Item("Edit project CPU default…", () => projects.EditCpu(project)),
                    Item("Delete project…", () => projects.Delete(project)) }
            };
            projectMenu.Opening += (_, _) => clear.IsEnabled = projects.HasFolder(project);
            return projectMenu;
        }
        if (node.Screen == Guid.Empty)
        {
            var sessionMenu = sessions.Menu();
            if (sessions.CanAssign())
                sessionMenu.Items.Add(Item(!sessions.Assigned() ? "Assign to project…" : "Move to project…",
                    sessions.Assign));
            if (sessions.Assigned())
                sessionMenu.Items.Add(Item("Remove from project", sessions.Unassign));
            return sessionMenu;
        }
        return screenMenu(node.Screen);
    }

    internal Task NewSession(Guid project) => projects.NewSession(project);

    internal Task RenameAsync(OverviewNode node, Func<Task> session, Func<Guid, Guid?, Task> screen) =>
        node.ProjectId is Guid project ? projects.Rename(project) :
        node.Screen == Guid.Empty ? session() : screen(node.Screen, node.Pane);
}
