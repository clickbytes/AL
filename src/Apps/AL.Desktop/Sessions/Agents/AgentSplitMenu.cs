using AL.Commands;
using Avalonia.Automation;
using Avalonia.Controls;

namespace AL.Desktop;

/// <summary>The menu entries that start an agent of a saved account in a new pane.</summary>
internal static class AgentSplitMenu
{
    internal static string Direction(WorkspaceAxis axis) =>
        axis == WorkspaceAxis.Horizontal ? "Split right" : "Split down";

    /// <param name="axis">The direction, when the menu already belongs to one. Otherwise each account offers both.</param>
    internal static void Fill(ItemCollection items, IReadOnlyList<AgentCommandProfile> accounts, WorkspaceAxis? axis,
        Func<Guid, WorkspaceAxis, Task> split, Func<Task> addAccount)
    {
        foreach (var account in accounts)
        {
            var label = $"{account.AdapterName} · {account.ProfileName}";
            var item = new MenuItem();
            ScreenOptionsMenu.ShowTrimmed(item, label);
            items.Add(item);
            if (axis is { } only)
            {
                Bind(item, only);
                continue;
            }
            AutomationProperties.SetName(item, label);
            foreach (var direction in Enum.GetValues<WorkspaceAxis>())
            {
                var action = new MenuItem { Header = Direction(direction) };
                Bind(action, direction);
                item.Items.Add(action);
            }

            void Bind(MenuItem action, WorkspaceAxis direction)
            {
                AutomationProperties.SetName(action, $"{Direction(direction)} with {label}");
                action.Click += async (_, _) => await split(account.ProfileId, direction);
            }
        }
        if (accounts.Count > 0) return;
        var add = new MenuItem { Header = AgentStartButton.AddLabel };
        add.Click += async (_, _) => await addAccount();
        items.Add(add);
    }
}
