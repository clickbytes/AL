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
    private readonly FilesActions actions;
    private FilePanel active;
    private FilePanel Other => active == left ? right : left;
    internal bool Busy { get; private set; }
    internal BusyIndicator Activity => popup.Activity;
    internal FileCopies Copies { get; } = new();
    internal FileContext Context => new(left.Folder, right.Folder, active == left, active.Current);
    internal event Action<Control, bool>? MenuRequested;
    internal event Action<string>? FolderOpened;
    internal event Action<FilePanel>? DockRequested;
    internal void AdoptPanel(FilePanel panel) => active.CopyFrom(panel);
    internal string[] SelectedPaths(bool filesOnly = false) => active.Selection(filesOnly);
    internal Task OpenFolderAsync(string folder) => ExecuteAsync(() => LoadAsync(active, folder));
    internal Task ReloadAsync() => ExecuteAsync(RefreshAsync);

    internal FilesView(FilesPalette colors, FilesActions actions, Action close)
    {
        this.actions = actions;
        active = left = new FilePanel("Left", colors);
        right = new FilePanel("Right", colors);
        foreach (var panel in new[] { left, right })
        {
            panel.Activated += Activate;
            panel.OpenRequested += source => { Activate(source); Run(OpenAsync); };
            panel.BrowseRequested += source => { Activate(source); Run(() => BrowseAsync(source)); };
            panel.MenuRequested += (anchor, pointer) => MenuRequested?.Invoke(anchor, pointer);
        }
        Activate(left);
        var panels = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 6, Children = { left, right } };
        Grid.SetColumn(right, 1);
        status = WorkspaceStyle.Label("", colors.Text);
        status.Name = "FilesStatus";
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        Child = popup = new FilesPopup(colors, panels, status, () => Run(RefreshAsync), close);
        popup.DockRequested += () => { if (!Busy) DockRequested?.Invoke(active); };
        popup.AddAction("F3", "View", () => Run(ViewAsync));
        popup.AddAction("F4", "Edit", () => Run(EditAsync));
        popup.AddAction("F5", "Copy", () => Run(() => TransferAsync(false)));
        popup.AddAction("F6", "Move", () => Run(() => TransferAsync(true)));
        popup.AddAction("F7", "New folder", () => Run(CreateFolderAsync));
        popup.AddAction("F8", "Delete", () => Run(DeleteAsync));
        popup.AddAction("Ctrl+Enter", "Insert path", () => Run(InsertAsync), terminal: true);
        popup.AddAction("Alt+Enter", "Terminal here", () => Run(ShellAsync), terminal: true);
        SizeChanged += (_, _) => popup.Fit();
        Tapped += (_, e) =>
        {
            if (e.Source != this) return;
            e.Handled = true;
            close();
        };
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
        active = panel;
        left.Highlight(panel == left);
        right.Highlight(panel == right);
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
        using var activity = Activity.Begin(panel == left ? "Loading left folder…" : "Loading right folder…");
        await ReadPanelAsync(panel, folder, select);
    }

    private async Task ReadPanelAsync(FilePanel panel, string folder, string? select = null)
    {
        var current = actions.Capture();
        using var reading = panel.Reading(folder);
        try
        {
            var listing = await Task.Run(() => LocalFiles.Read(folder));
            if (!current()) return;
            panel.Show(listing, select);
            if (panel.Folder is { } opened) FolderOpened?.Invoke(opened);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            if (!current()) return;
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
        if (e.Key == Key.L && e.KeyModifiers == KeyModifiers.Control)
        {
            e.Handled = true;
            if (!Busy) active.EditPath();
            return;
        }
        if (active.Editing)
        {
            if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None)
            {
                e.Handled = true;
                var path = active.Address?.Trim() ?? "";
                Run(() => LoadAsync(active, path));
            }
            return;
        }
        if (!active.InList) return;
        if ((e.Key, e.KeyModifiers) is (Key.F10, KeyModifiers.Shift) or (Key.OemPeriod, KeyModifiers.Control))
        {
            e.Handled = true;
            if (!Busy) active.RequestMenu();
            return;
        }
        if (e.Key == Key.Tab && e.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift)
        {
            e.Handled = true;
            Other.FocusList();
            return;
        }
        if (e.Key == Key.Space && e.KeyModifiers == KeyModifiers.None)
        {
            e.Handled = true;
            if (!Busy) active.ToggleMark();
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
        Run(command);
    }

    private void Run(Func<Task> command) => _ = UiCommand.RunAsync(() => ExecuteAsync(command), "Use Files");

    internal async Task ExecuteAsync(Func<Task> command)
    {
        if (Busy) return;
        Busy = true;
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
            RestoreFocus();
            Dispatcher.UIThread.Post(RestoreFocus, DispatcherPriority.Loaded);
        }
    }

    // Replacing a list can detach the focused row before its replacement is measured.
    private void RestoreFocus()
    {
        if (Busy || !actions.CanFocus || TopLevel.GetTopLevel(this) is not { } owner) return;
        var focus = owner.FocusManager?.GetFocusedElement();
        if (focus is null or WorkspaceToolHost || IsKeyboardFocusWithin) active.FocusList();
    }

    private Task OpenAsync() => active.Current switch
    {
        { IsFolder: true } item => LoadAsync(active, item.Path),
        { } item => actions.OpenAsync(item.Path),
        _ => Task.CompletedTask
    };

    private string SelectedFile => active.Current is { IsFolder: false } row
        ? row.Path : throw new IOException("Choose a file.");

    internal Task ViewAsync() => actions.PreviewAsync(SelectedFile);
    internal Task EditAsync() => FilesActions.EditAsync(SelectedFile);
    private Task ShellAsync() => Context.Here is { } folder ? actions.ShellAsync(folder) : Task.CompletedTask;

    private Task InsertAsync()
    {
        var paths = active.Selection();
        if (paths.Length == 0) throw new IOException("Choose a file or folder to insert.");
        return actions.InsertAsync(paths);
    }

    private async Task TransferAsync(bool move)
    {
        if (Other.Folder is not { } target) throw new IOException("Open a destination folder in the other panel.");
        var paths = active.Selection(filesOnly: true);
        if (paths.Length == 0)
            throw new IOException("Choose one or more files. Folder transfers are unavailable.");
        var transfer = new FileTransfer(paths, target, move);
        var current = actions.Capture();
        if (!await actions.ConfirmTransferAsync(transfer) || !current()) return;
        var direction = active == left ? "Left → Right" : "Right → Left";
        var result = await Copies.RunAsync(transfer, Activity, $"{(move ? "Moving" : "Copying")} · {direction}");
        if (!current())
        {
            actions.ReportTransfer(result);
            return;
        }
        status.Text = result;
        await RefreshAsync();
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
        if (active.Selection(filesOnly: true) is not [var file])
            throw new IOException("Choose a single file to delete.");
        var current = actions.Capture();
        if (await actions.DeleteAsync(file, Activity) && current())
        {
            status.Text = $"Deleted {Path.GetFileName(file)}.";
            await RefreshAsync();
        }
    }
}
