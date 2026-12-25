using AL.Commands;
using Avalonia.Automation;
using Avalonia.Controls;

namespace AL.Desktop;

/// <summary>The menu entries that start an agent of a saved account in a new pane.</summary>
internal static class AgentSplitMenu
{
    internal static string Direction(WorkspaceAxis axis) =>
        axis == WorkspaceAxis.Horizontal ? "Split right" : "Split down";

    internal static void Fill(ItemCollection items, IReadOnlyList<AgentCommandProfile> accounts, WorkspaceAxis axis,
        Func<Guid, WorkspaceAxis, Task> split, Func<Task> addAccount)
    {
        foreach (var account in accounts)
        {
            var label = $"{account.AdapterName} · {account.ProfileName}";
            var item = new MenuItem();
            ScreenOptionsMenu.ShowTrimmed(item, label);
            AutomationProperties.SetName(item, $"{Direction(axis)} with {label}");
            item.Click += async (_, _) => await split(account.ProfileId, axis);
            items.Add(item);
        }
        if (accounts.Count > 0) return;
        var add = new MenuItem { Header = AgentStartButton.AddLabel };
        add.Click += async (_, _) => await addAccount();
        items.Add(add);
    }
}
