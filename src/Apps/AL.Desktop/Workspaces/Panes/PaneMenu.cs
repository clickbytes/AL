using Avalonia.Controls;
using Avalonia.Input;

namespace AL.Desktop;

/// <summary>Another screen of the window that a pane can move to.</summary>
internal sealed record PaneScreenChoice(Guid Screen, string Title, bool Full);

/// <summary>
/// What a window can do with a pane beyond what the pane itself offers. A command acts on the active pane, a
/// question is asked about the pane of the menu. An entry without its command is not shown.
/// </summary>
internal sealed record PaneMenuCommands
{
    internal required Func<Guid, int> PaneCount { get; init; }
    internal required Func<bool> HostReady { get; init; }
    internal required Action Find { get; init; }
    internal required Func<TerminalLocation, TerminalPathActions> Locations { get; init; }
    internal required Func<LocationHit?, IEnumerable<WorkspaceCommand>> Context { get; init; }
    internal required Func<Task> ContextKey { get; init; }
    internal required Func<WorkspaceAxis, Task> Split { get; init; }
    internal required Action<ItemCollection, WorkspaceAxis, Func<bool>> FillAgents { get; init; }
    internal required Func<IReadOnlyList<ConnectionProfile>> SshProfiles { get; init; }
    internal required Func<ConnectionProfile, WorkspaceAxis, Task> ConnectSsh { get; init; }
    internal required Func<Guid, bool> IsZoomed { get; init; }
    internal required Func<Task> Zoom { get; init; }
    internal required Func<Guid, IReadOnlyList<PaneScreenChoice>> OtherScreens { get; init; }
    internal required Func<Task> ShowCopy { get; init; }
    internal required Func<Task> Rename { get; init; }
    /// <summary>The shortcut of an action of the catalog, shown beside its entry.</summary>
    internal required Func<string, KeyGesture?> Shortcut { get; init; }
}

/// <summary>The one menu of a pane: the same entries in the same order for every pane.</summary>
internal sealed class PaneMenu
{
    private readonly IPaneHandle pane;
    private readonly PaneMenuCommands commands;
    private readonly List<Action> refreshes = [];
    private readonly MenuItem openLink = new() { Header = "Open link", IsVisible = false };
    private readonly MenuItem copyLink = new() { Header = "Copy link address", IsVisible = false };
    private readonly Separator linkEnd = new() { IsVisible = false };
    private readonly List<Control> extras = [];
    private readonly List<Control> pathItems = [];
    private LinkHit? link;

    internal ContextMenu Menu { get; } = new();

    internal PaneMenu(IPaneHandle pane, PaneMenuCommands commands)
    {
        this.pane = pane;
        this.commands = commands;
        openLink.Click += async (_, _) => { if (link is { } hit) await pane.Terminal.OpenLinkAsync(hit); };
        copyLink.Click += async (_, _) => { if (link is { } hit) await pane.Terminal.CopyLinkAsync(hit); };
        Menu.Items.Add(openLink);
        Menu.Items.Add(copyLink);
        Menu.Items.Add(linkEnd);
        AddGroup(TextEntries());
        Menu.Items.Add(new Separator());
        AddGroup(SplitEntries());
        Menu.Items.Add(new Separator());
        AddGroup(PlaceEntries());
        Menu.Items.Add(new Separator());
        AddGroup(EndEntries());
        // Before the menu shows: after that the pointer has left the terminal, which forgets the link.
        Menu.Opening += (_, _) =>
        {
            var hit = pane.Terminal.TakeContextHit();
            ShowLink(hit?.Link);
            foreach (var action in commands.Context(hit)) pathItems.Add(ActionItem(action));
            if (hit?.Location is { } location)
                ShowPath(commands.Locations(location));
            else if (pathItems.Count > 0) pathItems.Add(new Separator());
            for (var index = 0; index < pathItems.Count; index++) Menu.Items.Insert(index, pathItems[index]);
        };
        Menu.Opened += (_, _) => Refresh();
        Menu.Closed += (_, _) => Reset();
    }

    /// <summary>Opens the menu by right-click or the menu key on these controls, and by More of the header.</summary>
    internal void Attach(PaneHeader header, params Control[] surfaces)
    {
        pane.Terminal.ContextActions = commands.ContextKey;
        pane.Terminal.OpenPath = location => commands.Locations(location).Open?.Execute() ?? Task.CompletedTask;
        foreach (var surface in surfaces) surface.ContextMenu = Menu;
        header.ContextMenu = Menu;
        header.BindMenu((anchor, added) => Show(header, anchor, added));
    }

    // The entries that the header has no room for come first.
    private void Show(Control owner, Control anchor, IReadOnlyList<Control> added)
    {
        if (added.Count > 0)
        {
            extras.AddRange(added);
            extras.Add(new Separator());
            for (var index = 0; index < extras.Count; index++) Menu.Items.Insert(index, extras[index]);
        }
        Menu.PlacementTarget = anchor;
        Menu.Placement = PlacementMode.BottomEdgeAlignedRight;
        Menu.Open(owner);
    }

    private void ShowLink(LinkHit? hit)
    {
        link = hit;
        openLink.IsVisible = copyLink.IsVisible = linkEnd.IsVisible = hit is not null;
    }

    private void ShowPath(TerminalPathActions actions)
    {
        var heading = new MenuItem { IsEnabled = false, Focusable = false };
        ScreenOptionsMenu.ShowTrimmed(heading, (actions.Open ?? actions.Common[0]).Target);
        pathItems.Add(heading);
        if (actions.Open is { } preview) pathItems.Add(ActionItem(preview));
        foreach (var command in actions.Common) pathItems.Add(ActionItem(command));
        var more = new MenuItem { Header = "More location actions" };
        foreach (var command in actions.More) more.Items.Add(ActionItem(command));
        pathItems.Add(more);
        pathItems.Add(new Separator());
    }

    private static MenuItem ActionItem(WorkspaceCommand command)
    {
        var item = new MenuItem { Header = command.Title, IsEnabled = command.UnavailableReason is null };
        ToolTip.SetTip(item, command.UnavailableReason ?? command.Target);
        item.Click += (_, _) => _ = UiCommand.RunAsync(command.Execute, command.Title);
        return item;
    }

    private void Refresh()
    {
        foreach (var refresh in refreshes) refresh();
    }

    private void Reset()
    {
        ShowLink(null);
        foreach (var item in pathItems) Menu.Items.Remove(item);
        pathItems.Clear();
        foreach (var extra in extras) Menu.Items.Remove(extra);
        extras.Clear();
        Menu.PlacementTarget = null;
        Menu.Placement = PlacementMode.Pointer;
    }

    private void AddGroup(IEnumerable<MenuItem> items)
    {
        foreach (var item in items) Menu.Items.Add(item);
    }

    private bool Running => pane.Controller.Current is { Exited: false };
    private bool Writable => Running && !pane.Controller.Busy && pane.Controller.ActiveWriter is not null;
    private bool HasOutput => pane.Terminal.SearchFrame is not null;
    private bool HasRoom => commands.PaneCount(pane.PaneId) < WorkspaceLayout.MaximumPanes;

    private IEnumerable<MenuItem> TextEntries()
    {
        yield return Shown(Entry("Copy", () => pane.Terminal.CopySelectionAsync(), () => pane.Terminal.HasSelection),
            WorkspaceActionIds.Copy);
        yield return Shown(Entry("Paste", () => pane.Terminal.RequestPasteAsync(), () => Writable && HasOutput),
            WorkspaceActionIds.Paste);
        yield return Entry("Select all", Done(() => pane.Terminal.SelectLoadedText()), () => HasOutput);
        yield return Shown(Entry("Find…", Done(commands.Find), () => HasOutput), WorkspaceActionIds.Find);
    }

    private IEnumerable<MenuItem> SplitEntries()
    {
        bool CanSplit() => commands.HostReady() && HasRoom;
        yield return Shown(Entry("Split right", () => commands.Split(WorkspaceAxis.Horizontal), CanSplit),
            WorkspaceActionIds.PaneSplitRight);
        yield return Shown(Entry("Split down", () => commands.Split(WorkspaceAxis.Vertical), CanSplit),
            WorkspaceActionIds.PaneSplitDown);
        foreach (var axis in Enum.GetValues<WorkspaceAxis>())
            yield return Submenu($"{AccountMenu.Direction(axis)} with agent", CanSplit,
                items => commands.FillAgents(items, axis, pane.Activate));
        var ssh = Submenu("Split with SSH connection", CanSplit, items =>
        {
            foreach (var profile in commands.SshProfiles())
            {
                var target = new MenuItem { Header = profile.Name };
                foreach (var axis in Enum.GetValues<WorkspaceAxis>())
                    target.Items.Add(Item(AccountMenu.Direction(axis), () => commands.ConnectSsh(profile, axis)));
                items.Add(target);
            }
        });
        refreshes.Add(() => ssh.IsVisible = commands.SshProfiles().Count > 0);
        yield return ssh;
    }

    private IEnumerable<MenuItem> PlaceEntries()
    {
        var zoom = Entry("Zoom pane", commands.Zoom,
            () => commands.IsZoomed(pane.PaneId) || commands.PaneCount(pane.PaneId) > 1);
        refreshes.Add(() => zoom.Header = commands.IsZoomed(pane.PaneId) ? "Restore pane" : "Zoom pane");
        yield return Shown(zoom, WorkspaceActionIds.PaneZoom);
        yield return Submenu("Move to another screen", () => Running, items =>
        {
            foreach (var screen in commands.OtherScreens(pane.PaneId))
            {
                var choice = Item(screen.Full ? $"{screen.Title} · No room" : screen.Title,
                    () => pane.MoveAsync(new(screen.Screen, InNewWindow: false)));
                choice.IsEnabled = !screen.Full;
                items.Add(choice);
            }
            var alone = commands.PaneCount(pane.PaneId) == 1;
            var newScreen = Item("New screen", () => pane.MoveAsync(PaneDestination.NewScreen));
            newScreen.IsEnabled = !alone;
            items.Add(newScreen);
            items.Add(Item("New window", () => pane.MoveAsync(PaneDestination.NewWindow)));
        });
        yield return Entry("Show read-only copy below", commands.ShowCopy, () => Running && HasRoom);
    }

    private IEnumerable<MenuItem> EndEntries()
    {
        yield return Entry("Rename…", commands.Rename);
        yield return Shown(Entry("Close pane", pane.CloseAsync), WorkspaceActionIds.PaneClose);
        yield return Entry("Move to background", pane.MoveToBackgroundAsync, () => Running);
        yield return Entry("End terminal…", pane.EndAsync, () => Writable);
    }

    private MenuItem Shown(MenuItem item, string action)
    {
        refreshes.Add(() => item.InputGesture = commands.Shortcut(action));
        return item;
    }

    // Choosing an entry selects its pane first.
    private MenuItem Item(string header, Func<Task> run)
    {
        var item = new MenuItem { Header = header };
        item.Click += async (_, _) => { if (pane.Activate()) await run(); };
        return item;
    }

    private MenuItem Entry(string header, Func<Task> run, Func<bool>? available = null)
    {
        var item = Item(header, run);
        if (available is not null) refreshes.Add(() => item.IsEnabled = available());
        return item;
    }

    private MenuItem Submenu(string header, Func<bool> available, Action<ItemCollection> fill)
    {
        var item = new MenuItem { Header = header };
        refreshes.Add(() =>
        {
            item.Items.Clear();
            fill(item.Items);
            item.IsEnabled = available();
        });
        return item;
    }

    private static Func<Task> Done(Action action) => () =>
    {
        action();
        return Task.CompletedTask;
    };
}
