namespace AL.Desktop;

/// <summary>Commands, shortcuts, the dock, Settings, connections and extensions.</summary>
internal sealed class CommandParts
{
    internal CommandParts(WindowContext window, PartOwner owner)
    {
        var dialogs = window.Dialogs;
        Scope = new(window.Active, window.Panes, window.Navigation, () => dialogs.IsOpen, window.Phases, window.Host);
        Shortcuts = new(window.Panes);
        TextSize = new(window.Panes, window.Settings, window.Layout);
        Catalog = new(window.Life, () => Task.Run(() => ConnectionProfileStore.Open().List().ToArray()));
    }

    internal ConnectionCatalog Catalog { get; }
    internal CommandScope Scope { get; }
    internal CommandTextSize TextSize { get; }
    internal ShortcutBindings Shortcuts { get; }
}
