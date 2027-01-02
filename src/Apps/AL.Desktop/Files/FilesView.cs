using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace AL.Desktop;

internal sealed class FilesView : Border
{
    private readonly FilesPopup popup;
    private readonly FilePanel left, right;
    private readonly TextBlock status;
    private readonly FileSideView side;
    private readonly FilePanelDrag drag;
    private readonly FilePlaces places;
    private readonly Dictionary<FilePanel, FileTerminalPlace> following = [];
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private FileActionState State => FileActionState.From(active, Other, active == left);
    internal bool HiddenMarks => !active.Recursive && active.HiddenMarks;
    internal bool CanRename => !active.Recursive && !active.HasMarks && active.Current is { IsParent: false };
    private readonly FilesActions actions;
    private FilePanel active;
    private FilePanel Other => active == left ? right : left;
    internal bool Busy { get; private set; }
    internal BusyIndicator Activity => popup.Activity;
    internal FileCopies Copies { get; } = new();
    internal FileContext Context => new(left.Folder, right.Folder, active == left, active.Current, active.Recursive);
    internal event Action<Control, bool>? MenuRequested;
    internal event Action<string>? FolderOpened;
    internal event Action<FilePanel>? DockRequested;
    internal void AdoptPanel(FilePanel panel) => active.CopyFrom(panel);
    internal string[] SelectedPaths(bool filesOnly = false)
    {
        if (HiddenMarks) return [];
        if (!active.Recursive) return active.Selection(filesOnly);
        return active.Current is { IsParent: false } row && (!filesOnly || !row.IsFolder) ? [row.Path] : [];
    }
    internal Task OpenFolderAsync(string folder) => ExecuteAsync(() => LoadAsync(active, folder));
    internal Task ReloadAsync() => ExecuteAsync(RefreshAsync);

    internal FilesView(FilesPalette colors, FilesActions actions, Action close, FilePlaces places,
        Func<TerminalTheme> theme, Func<Task> basket)
    {
        this.actions = actions;
        this.places = places;
        active = left = new FilePanel("Left", colors);
        right = new FilePanel("Right", colors);
        side = new FileSideView(colors, theme, CloseSide, folder => Run(() => LoadAsync(active, folder)));
        foreach (var panel in new[] { left, right })
        {
            panel.Activated += Activate;
            panel.NavigateRequested += (source, path) =>
            {
                if (Busy) { source.NavigationFailed(); return; }
                Activate(source);
                Run(() => LoadAsync(source, path));
            };
            panel.OpenRequested += source => { Activate(source); Run(OpenAsync); };
            panel.BrowseRequested += source => { Activate(source); Run(() => BrowseAsync(source)); };
            panel.MenuRequested += (anchor, pointer) => MenuRequested?.Invoke(anchor, pointer);
        }
        var splitter = new GridSplitter
        {
            Name = "FilesSplitter", Width = 6, Background = Brushes.Transparent,
            ResizeDirection = GridResizeDirection.Columns, ResizeBehavior = GridResizeBehavior.PreviousAndNext,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch
        };
        ToolTip.SetTip(splitter, "Drag to resize · Double-click for equal panels");
        AutomationProperties.SetName(splitter, "Resize file panels");
        var panels = new Grid { ColumnDefinitions = new ColumnDefinitions("*,6,*"), Children = { left, splitter, right, side } };
        panels.ColumnDefinitions[0].MinWidth = panels.ColumnDefinitions[2].MinWidth = 210;
        splitter.DoubleTapped += (_, e) =>
        {
            panels.ColumnDefinitions[0].Width = panels.ColumnDefinitions[2].Width = GridLength.Star;
            e.Handled = true;
        };
        Grid.SetColumn(splitter, 1);
        Grid.SetColumn(right, 2);
        status = WorkspaceStyle.Label("", colors.Text);
        status.Name = "FilesStatus";
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        Child = popup = new FilesPopup(colors, panels, status, () => Run(RefreshAsync), close);
        popup.DockRequested += () =>
        {
            if (Busy) return;
            if (active.Recursive) { status.Text = "Show the result in its folder before docking."; return; }
            DockRequested?.Invoke(active);
        };
        popup.AddOption("FilesPlaces", WorkspaceIcon.Bookmark, "Locations · Alt+F1 left, Alt+F2 right", () => ShowPlaces(active));
        popup.AddOption("FilesSwap", WorkspaceIcon.Swap, "Swap panels", Swap);
        popup.AddOption("FilesViews", WorkspaceIcon.Layout, "Compact, details, preview or tree · Ctrl+1–4", () =>
        {
            if (!Busy) _ = UiCommand.RunAsync(() => places.ViewAsync(SetView, actions.Capture()), "Choose Files view");
        });
        popup.AddOption("FilesBasket", WorkspaceIcon.Basket, "File basket", () =>
        {
            if (!Busy) _ = UiCommand.RunAsync(basket, "Open file basket");
        });
        popup.AddOption("FilesActions", WorkspaceIcon.More, "Actions for selection · Shift+F10", () =>
        {
            if (!Busy) active.RequestMenu();
        });
        popup.AddAction("F3", "View", () => Run(ViewAsync));
        popup.AddAction("F4", "Edit", () => Run(EditAsync));
        popup.AddAction("F5", "Copy", () => Run(() => TransferAsync(false)));
        popup.AddAction("F6", "Move", () => Run(() => TransferAsync(true)));
        popup.AddAction("F7", "New folder", () => Run(CreateFolderAsync));
        popup.AddAction("F8", "Delete", () => Run(DeleteAsync));
        popup.AddAction("Ctrl+Enter", "Insert path", () => Run(InsertAsync), terminal: true);
        popup.AddAction("Alt+Enter", "Terminal here", () => Run(ShellAsync), terminal: true);
        drag = new FilePanelDrag(this, left, right, () => !Busy && !side.IsVisible,
            text => status.Text = text, move => Run(() => TransferAsync(move)));
        left.Changed += Changed;
        right.Changed += Changed;
        Activate(left);
        timer.Tick += (_, _) => FollowFolders();
        DetachedFromVisualTree += (_, _) => Suspend();
        SizeChanged += (_, _) => popup.Fit();
        Tapped += (_, e) =>
        {
            if (e.Source != this) return;
            e.Handled = true;
            close();
        };
        AddHandler(PointerPressedEvent, (_, _) =>
        {
            if (!Busy) status.Text = "";
        }, RoutingStrategies.Tunnel);
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
    }

    internal void FocusPanel() => active.FocusList();

    internal void ApplyAppearance(ResolvedAppearance appearance)
    {
        popup.SetElevation(appearance, floating: true);
        Background = appearance.ReducedEffects ? Brushes.Transparent : Brush.Parse("#50000000");
        Avalonia.Controls.Documents.TextElement.SetFontFamily(popup, new FontFamily(appearance.TerminalFamily));
    }

    private void Activate(FilePanel panel)
    {
        if (active != panel && side.IsVisible) side.Close();
        active = panel;
        left.Highlight(panel == left);
        right.Highlight(panel == right);
        Changed();
    }

    private void Changed()
    {
        popup.Update(State, Busy, following.GetValueOrDefault(active)?.Label, side.IsVisible);
        side.Update(active);
    }

    internal void Suspend()
    {
        timer.Stop();
        following.Clear();
        side.Close();
        left.StopSearch();
        right.StopSearch();
    }

    internal bool TryDismiss()
    {
        if (drag.Cancel()) return true;
        if (side.IsVisible) { CloseSide(); return true; }
        return active.TryDismiss();
    }

    private void CloseSide()
    {
        side.Close();
        Changed();
        FocusPanel();
    }

    private void SetView(int mode)
    {
        if (Busy) return;
        if (mode is 1 or 2)
        {
            side.Close();
            active.SetDetails(mode == 2);
        }
        else if (side.IsVisible && side.Tree == (mode == 4)) side.Close();
        else side.Open(active, mode == 4, active == left);
        Changed();
        FocusPanel();
    }

    private void Swap()
    {
        if (Busy) return;
        side.Close();
        var a = following.GetValueOrDefault(left);
        var b = following.GetValueOrDefault(right);
        following.Clear();
        if (a is not null) following[right] = a;
        if (b is not null) following[left] = b;
        var target = Other;
        left.SwapWith(right);
        Activate(target);
        FocusPanel();
    }

    private void ShowPlaces(FilePanel panel)
    {
        if (Busy) return;
        side.Close();
        Activate(panel);
        Run(() => places.PickAsync(panel, panel == left, actions.Capture(),
            path => LoadAsync(panel, path), place =>
            {
                if (place is null) following.Remove(panel);
                else { following[panel] = place; timer.Start(); }
            }, () => BrowseAsync(panel)));
    }

    private void FollowFolders()
    {
        if (following.Count == 0) { timer.Stop(); return; }
        if (Busy || !actions.CanFocus || !IsEffectivelyVisible) return;
        foreach (var (panel, place) in following.ToArray())
        {
            if (panel.Editing || panel.Searching || panel.HasMarks) continue;
            if (place.Folder() is not { } path) { following.Remove(panel); Changed(); continue; }
            if (string.Equals(panel.Folder, path, StringComparison.OrdinalIgnoreCase)) continue;
            Run(() => ReadPanelAsync(panel, path, follow: place));
            return;
        }
    }

    internal Task EnterAsync(string? suggestion, string? requested, string? select = null)
    {
        if (requested is not null) Activate(left);
        active.FocusList();
        return ExecuteAsync(async () =>
        {
            var first = requested ?? left.Folder ?? suggestion ?? LocalFiles.Home;
            var second = right.Folder ?? LocalFiles.Home;
            using var activity = Activity.Begin("Loading folders…");
            await Task.WhenAll(ReadPanelAsync(left, first, select), ReadPanelAsync(right, second));
            if (select is not null && !string.Equals(left.Current?.Path, select, StringComparison.OrdinalIgnoreCase) &&
                string.IsNullOrEmpty(status.Text)) status.Text = $"File unavailable in this folder — {select}";
        });
    }

    private async Task LoadAsync(FilePanel panel, string folder, string? select = null)
    {
        following.Remove(panel);
        using var activity = Activity.Begin(panel == left ? "Loading left folder…" : "Loading right folder…");
        await ReadPanelAsync(panel, folder, select);
    }

    private async Task ReadPanelAsync(FilePanel panel, string folder, string? select = null, FileTerminalPlace? follow = null)
    {
        var current = actions.Capture();
        using var reading = panel.Reading(folder);
        try
        {
            var listing = await Task.Run(() => LocalFiles.Read(folder));
            if (!current()) return;
            if (follow is not null && (following.GetValueOrDefault(panel) != follow || panel.Editing ||
                panel.Searching || panel.HasMarks || !string.Equals(follow.Folder(), folder, StringComparison.OrdinalIgnoreCase))) return;
            panel.Show(listing, select);
            if (panel.Folder is { } opened) FolderOpened?.Invoke(opened);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            if (!current()) return;
            panel.NavigationFailed();
            following.Remove(panel);
            status.Text = $"{folder} — {failure.Message}";
            if (panel.Folder is null && folder != LocalFiles.Home)
            {
                var home = await Task.Run(() => LocalFiles.Read(LocalFiles.Home));
                if (current()) panel.Show(home);
            }
        }
    }

    private async Task RefreshAsync()
    {
        using var activity = Activity.Begin("Refreshing folders…");
        await Task.WhenAll(ReadPanelAsync(left, left.Folder ?? LocalFiles.Home),
            ReadPanelAsync(right, right.Folder ?? LocalFiles.Home));
    }

    private async Task BrowseAsync(FilePanel panel)
    {
        var current = actions.Capture();
        if (await actions.PickFolderAsync() is { } path && current()) await LoadAsync(panel, path);
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (Busy) return;
        status.Text = "";
        if (active.HandleKey(e)) { e.Handled = true; return; }
        if ((e.Key, e.KeyModifiers) is (Key.F1 or Key.F2, KeyModifiers.Alt))
        {
            e.Handled = true;
            ShowPlaces(e.Key == Key.F1 ? left : right);
            return;
        }
        if (!active.InList) return;
        if (e.KeyModifiers == KeyModifiers.Control && e.Key is Key.D1 or Key.D2 or Key.D3 or Key.D4)
        {
            e.Handled = true;
            SetView((int)e.Key - (int)Key.D0);
            return;
        }
        Func<Task>? extra = (e.Key, e.KeyModifiers) switch
        {
            (Key.F2, KeyModifiers.None) => RenameAsync,
            (Key.P, KeyModifiers.Alt) => PropertiesAsync,
            (Key.O, KeyModifiers.Control) => CompareAsync,
            (Key.Left or Key.Right, KeyModifiers.Control) => OpenOtherAsync,
            _ => null
        };
        if (extra is not null)
        {
            e.Handled = true;
            _ = UiCommand.RunAsync(extra, "Files");
            return;
        }
        if ((e.Key, e.KeyModifiers) is (Key.F10, KeyModifiers.Shift) or (Key.OemPeriod, KeyModifiers.Control))
        {
            e.Handled = true;
            if (!Busy) active.RequestMenu();
            return;
        }
        if (e.Key == Key.Tab && e.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift)
        {
            e.Handled = true;
            side.Close();
            Other.FocusList();
            return;
        }
        if (e.Key == Key.Space && e.KeyModifiers == KeyModifiers.None)
        {
            e.Handled = true;
            if (!active.Recursive) active.ToggleMark();
            return;
        }
        Func<Task>? command = (e.Key, e.KeyModifiers) switch
        {
            (Key.Enter, KeyModifiers.None) => OpenAsync,
            (Key.Enter, KeyModifiers.Control) => InsertAsync,
            (Key.Enter, KeyModifiers.Alt) => ShellAsync,
            (Key.Back, KeyModifiers.None) when active.Folder is { } path && Path.GetDirectoryName(path) is { } parent
                => () => LoadAsync(active, parent),
            (Key.F3, KeyModifiers.None) => ViewAsync,
            (Key.F4, KeyModifiers.None) => EditAsync,
            (Key.F5, KeyModifiers.None) => () => TransferAsync(false),
            (Key.F6, KeyModifiers.None) => () => TransferAsync(true),
            (Key.F7, KeyModifiers.None) => CreateFolderAsync,
            (Key.F8, KeyModifiers.None) => DeleteAsync,
            (Key.R, KeyModifiers.Control) => RefreshAsync,
            _ => null
        };
        if (command is null) return;
        e.Handled = true;
        var action = e.Key == Key.Enter ? e.KeyModifiers == KeyModifiers.Control ? "Ctrl+Enter" : null : e.Key.ToString();
        if (action is "F3" or "F4" or "F5" or "F6" or "F7" or "F8" or "Ctrl+Enter")
        {
            if (State.Blocker(action) is { } reason) { status.Text = reason; return; }
            if (side.IsVisible && action is "F5" or "F6") { status.Text = "Close the side view first."; return; }
        }
        Run(command);
    }

    private void Run(Func<Task> command) => _ = UiCommand.RunAsync(() => ExecuteAsync(command), "Use Files");

    internal async Task ExecuteAsync(Func<Task> command)
    {
        if (Busy) return;
        Busy = true;
        Changed();
        status.Text = "";
        try { await command(); }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or Win32Exception
            or ArgumentException or NotSupportedException)
        {
            status.Text = failure.Message;
        }
        finally
        {
            Busy = false;
            Changed();
            RestoreFocus();
            Dispatcher.UIThread.Post(RestoreFocus, DispatcherPriority.Loaded);
        }
    }

    // Replacing a list can detach the focused row before its replacement is measured.
    private void RestoreFocus()
    {
        if (Busy || !actions.CanFocus || TopLevel.GetTopLevel(this) is not { } owner) return;
        var focus = owner.FocusManager?.GetFocusedElement();
        if (focus is TextBox && (active.Editing || active.Searching)) return;
        if (focus is null or WorkspaceToolHost || IsKeyboardFocusWithin) active.FocusList();
    }

    private Task OpenAsync() => active.Current switch
    {
        { IsFolder: true } item => LoadAsync(active, item.Path),
        { } item => active.Recursive ? actions.PreviewAsync(item.Path) : actions.OpenAsync(item.Path),
        _ => Task.CompletedTask
    };

    private string SelectedFile => active.Current is { IsFolder: false } row
        ? row.Path : throw new IOException("Choose a file.");

    internal Task ViewAsync() => actions.PreviewAsync(SelectedFile);
    internal Task EditAsync() => FilesActions.EditAsync(SelectedFile);
    private Task ShellAsync() => Context.Here is { } folder ? actions.ShellAsync(folder) : Task.CompletedTask;

    private Task InsertAsync()
    {
        var paths = SelectedPaths();
        if (paths.Length == 0) throw new IOException("Choose a file or folder to insert.");
        return actions.InsertAsync(paths);
    }

    private async Task TransferAsync(bool move)
    {
        if (Other.Folder is not { } target) throw new IOException("Open a destination folder in the other panel.");
        if (State.Blocker("F5") is { } reason) throw new IOException(reason);
        if (side.IsVisible) throw new IOException("Close the side view to see the destination.");
        var paths = SelectedPaths();
        if (paths.Length == 0) throw new IOException("Choose one or more files or folders.");
        var transfer = new FileTransfer(paths, target, move) { ExpectedFolders = active.MarkedFolders() };
        var current = actions.Capture();
        var source = active.Folder!;
        var direction = active == left ? "Left → Right" : "Right → Left";
        using (Activity.Begin("Checking destination…"))
            transfer = await Task.Run(transfer.Review);
        if (!current() || !await actions.ConfirmTransferAsync(transfer) || !current()) return;
        var operation = Copies.RunAsync(transfer, Activity, $"{(move ? "Moving" : "Copying")} · {direction}");
        _ = UiCommand.RunAsync(() => FinishTransferAsync(operation, current, source, target), transfer.Action);
    }

    private async Task FinishTransferAsync(Task<string> operation, Func<bool> current, string source, string destination)
    {
        var result = await operation;
        if (!current() || Busy || Copies.Running)
        {
            actions.ReportTransfer(result);
            return;
        }
        status.Text = result;
        bool NeedsUpdate(FilePanel panel) => !panel.Searching && !panel.Editing &&
            (FileHistory.Same(panel.Folder, source) || FileHistory.Same(panel.Folder, destination));
        var refresh = new[] { left, right }.Where(NeedsUpdate).ToArray();
        if (refresh.Length == 0) { actions.ReportTransfer(result); return; }
        await ExecuteAsync(async () =>
        {
            await Task.WhenAll(refresh.Select(p => ReadPanelAsync(p, p.Folder!)));
            if (string.IsNullOrEmpty(status.Text)) status.Text = result;
        });
    }

    internal Task RenameAsync() => ExecuteAsync(async () =>
    {
        if (!CanRename || active.Current is not { } entry) throw new IOException("Clear marks and select one item to rename.");
        var source = active;
        var folder = source.Folder!;
        var current = actions.Capture();
        if (await actions.RenameAsync(entry) is not { } renamed || !current()) return;
        await ReadPanelAsync(source, folder, renamed);
        if (current() && string.Equals(Other.Folder, folder, StringComparison.OrdinalIgnoreCase))
            await ReadPanelAsync(Other, folder);
    });

    internal void ShowGit(ReviewStatus snapshot)
    {
        if (!active.Scanning && active.Folder is { } path)
            active.ShowGit(FileGit.Badges(snapshot, path));
    }

    internal Task CompareAsync() => ExecuteAsync(() =>
        left.Folder is { } first && right.Folder is { } second
            ? actions.CompareAsync(first, second) : Task.CompletedTask);

    internal Task PropertiesAsync() => ExecuteAsync(() => active.Current is { IsParent: false } row
        ? actions.PropertiesAsync(row) : Task.CompletedTask);

    internal Task OpenOtherAsync() => ExecuteAsync(async () =>
    {
        if (Context.Here is not { } path) return;
        side.Close();
        var target = Other;
        var current = actions.Capture();
        await LoadAsync(target, path);
        if (current() && actions.CanFocus && string.IsNullOrEmpty(status.Text) &&
            string.Equals(target.Folder, path, StringComparison.OrdinalIgnoreCase)) Activate(target);
    });

    internal async Task FindHereAsync()
    {
        if (Busy || Context.Here is not { } path) return;
        var panel = active;
        if (!string.Equals(path, panel.Folder, StringComparison.OrdinalIgnoreCase))
            await ExecuteAsync(() => LoadAsync(panel, path));
        if (actions.CanFocus && active == panel && string.Equals(path, panel.Folder, StringComparison.OrdinalIgnoreCase))
            panel.Find(true);
    }

    private async Task CreateFolderAsync()
    {
        var current = actions.Capture();
        if (active.Folder is not { } parent || await actions.FolderNameAsync() is not { } name || !current()) return;
        using var activity = Activity.Begin("Creating folder…");
        var panel = active;
        var path = await Task.Run(() => LocalFiles.CreateFolder(parent, name));
        if (!current()) return;
        await ReadPanelAsync(panel, parent, path);
        if (current() && Other.Folder == parent) await ReadPanelAsync(Other, parent);
    }

    private async Task DeleteAsync()
    {
        if (State.Blocker("F8") is { } reason) throw new IOException(reason);
        if (SelectedPaths(filesOnly: true) is not [var file])
            throw new IOException("Choose a single file to delete.");
        var current = actions.Capture();
        if (await actions.DeleteAsync(file, Activity) && current())
        {
            status.Text = $"Deleted {Path.GetFileName(file)}.";
            await RefreshAsync();
        }
    }
}
