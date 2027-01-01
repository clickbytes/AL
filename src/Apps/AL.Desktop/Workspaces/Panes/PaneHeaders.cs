using Avalonia.Controls;

namespace AL.Desktop;

/// <summary>A header can outlive its binding. Resolve it again before acting on its tools or menu.</summary>
internal sealed class PaneHeaders(IPanes state, WindowPhases phases, SessionController host, INavigator navigator,
    PaneInputController input, ICommandRunner commands, LaunchDefaults defaults, Func<string, string> shellName,
    Func<WorkspaceAxis, Task> split, Action<ItemCollection, WorkspaceAxis, Func<bool>> fillAgents,
    Action<Guid, Control> showResources)
{
    internal PaneHeader? ResolveHeader(Guid id)
    {
        if (phases.IsClosing || phases.IsChangingLayout) return null;
        return state.Views.GetValueOrDefault(id)?.Header;
    }

    internal void BindHeader(PaneHeader header, Func<Guid?> getId)
    {
        input.Bind(header, getId);
        header.BindResources(anchor =>
        {
            if (getId() is Guid id && ResolveHeader(id) == header)
                showResources(id, anchor);
        });
        bool ActivateTarget() => ActivatePane(header, getId);

        header.BindTools(axis => ActivateTarget() ? split(axis) : Task.CompletedTask,
            (items, axis) => FillSplitMenu(items, axis, ActivateTarget),
            () => ActivateTarget() ? commands.RunAsync(WorkspaceActionIds.PaneClose) : Task.CompletedTask);
    }

    internal bool ActivatePane(PaneHeader header, Func<Guid?> getId)
    {
        if (host.Busy || getId() is not Guid id || ResolveHeader(id) != header) return false;
        navigator.ActivatePane(id);
        return state.ActiveLayout?.ActivePaneId == id;
    }

    // What a split button offers beside its own click: the default shell, then each account.
    private void FillSplitMenu(ItemCollection items, WorkspaceAxis axis, Func<bool> select)
    {
        if (defaults.ShellFrom(host.Shells) is { } shell)
        {
            var item = new MenuItem { Header = $"{shellName(shell)} · Default" };
            item.Click += async (_, _) => { if (select()) await split(axis); };
            items.Add(item);
        }
        fillAgents(items, axis, select);
    }
}
