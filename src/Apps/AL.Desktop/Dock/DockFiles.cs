using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

// A single browser beside the terminal. File operations with a destination stay in the two-panel popup.
internal sealed class DockFiles : DockPanel
{
    internal FilePanel Panel { get; }
    private readonly TextBlock message;
    private readonly BusyIndicator activity;
    private readonly Button pin;
    private readonly Func<string, Task> preview;
    private readonly Func<Task<string?>> pickFolder;
    private bool pinned;
    private string? requested;
    private int revision;

    internal DockFiles(FilesPalette colors, Action expand, Func<Task<string?>> pickFolder, Func<string, Task> preview)
    {
        this.preview = preview;
        this.pickFolder = pickFolder;
        Margin = new Thickness(4, 5, 6, 6);
        Panel = new FilePanel("Dock", colors);
        Panel.Highlight(true);
        var popup = WorkspaceButtonStyle.CreateOutline("Open Files", colors.Text, colors.Border, "DockFilesExpand");
        popup.Click += (_, _) => expand();
        pin = WorkspaceButtonStyle.CreateOutline("Pin folder", colors.Text, colors.Border, "DockFilesPin");
        pin.Click += (_, _) => SetPinned(!pinned);
        var bar = new WrapPanel { Children = { pin, popup }, Margin = new Thickness(0, 0, 0, 5) };
        SetDock(bar, Dock.Top);
        Children.Add(bar);
        message = WorkspaceStyle.Label("", colors.Muted);
        message.TextWrapping = TextWrapping.Wrap;
        message.MaxLines = 3;
        activity = new BusyIndicator(colors.Accent, message) { Name = "DockFilesActivity" };
        SetDock(activity, Dock.Bottom);
        Children.Add(activity);
        Children.Add(Panel);
        Panel.NavigateRequested += (_, folder) => Load(folder, true);
        Panel.OpenRequested += _ => Open();
        Panel.BrowseRequested += panel => _ = UiCommand.RunAsync(PickAsync, "Choose dock folder");
        Panel.MenuRequested += (_, _) => expand();
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
    }

    private void SetPinned(bool value)
    {
        pinned = value;
        pin.Content = value ? "Follow pane" : "Pin folder";
        if (!value) requested = null;
    }

    internal void InvalidatePending()
    {
        revision++;
        Panel.StopSearch();
        requested = null;
        activity.Clear();
    }

    internal Func<bool> Capture()
    {
        var ticket = revision;
        return () => ticket == revision;
    }

    internal void Follow(string? folder)
    {
        if (pinned || Panel.Editing || Panel.Searching || Panel.HasMarks) return;
        var target = folder ?? LocalFiles.Home;
        if (!string.Equals(target, requested, StringComparison.OrdinalIgnoreCase)) Load(target);
    }

    internal void Adopt(FilePanel source)
    {
        revision++;
        activity.Clear();
        SetPinned(true);
        Panel.CopyFrom(source);
        requested = Panel.Folder;
        message.Text = "";
    }

    private void Load(string folder, bool manual = false)
    {
        if (manual) SetPinned(true);
        requested = folder;
        var ticket = ++revision;
        _ = UiCommand.RunAsync(async () =>
        {
            using var loading = activity.Begin(pinned ? "Loading pinned folder…" : "Following terminal folder…");
            try
            {
                var listing = await Task.Run(() => LocalFiles.Read(folder));
                if (ticket != revision) return;
                if (!manual && (Panel.Editing || Panel.Searching || Panel.HasMarks))
                {
                    requested = null;
                    return;
                }
                var focused = Panel.IsKeyboardFocusWithin;
                Panel.Show(listing);
                message.Text = "";
                if (focused && IsEffectivelyVisible) Panel.FocusList();
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                if (ticket == revision) { Panel.NavigationFailed(); message.Text = failure.Message; }
            }
        }, "Read dock folder");
    }

    private async Task PickAsync()
    {
        var current = Capture();
        if (await pickFolder() is { } path && current()) Load(path, true);
    }

    private void Open()
    {
        if (Panel.Current is not { } entry) return;
        if (entry.IsFolder) Load(entry.Path, true);
        else _ = UiCommand.RunAsync(() => preview(entry.Path), "Preview file");
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (Panel.HandleKey(e)) { e.Handled = true; return; }
        else if (e.Key == Key.R && e.KeyModifiers == KeyModifiers.Control && Panel.Folder is { } folder) Load(folder);
        else if (e.KeyModifiers != KeyModifiers.None) return;
        else if (Panel.Editing && e.Key == Key.Enter) Load(Panel.Address?.Trim() ?? "", true);
        else if (!Panel.InList) return;
        else if (e.Key == Key.Enter || e.Key == Key.F3 && Panel.Current is { IsFolder: false }) Open();
        else if (e.Key == Key.Space && !Panel.Recursive) Panel.ToggleMark();
        else if (e.Key == Key.Back && Panel.Folder is { } path && Path.GetDirectoryName(path) is { } parent) Load(parent, true);
        else return;
        e.Handled = true;
    }
}
