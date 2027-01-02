using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>Show the change list and let the user preview either side without synchronising folders.</summary>
internal sealed class FolderComparisonDialog(IDialogs dialogs, Func<bool> current)
{
    internal async Task ShowAsync(string left, string right)
    {
        if (!current()) return;
        using var stop = new CancellationTokenSource();
        var report = await PreviewRead.RunAsync(dialogs, "Compare folders", "Comparing names, sizes and dates…",
            Task.Run(() => FolderComparison.Read(left, right, stop.Token)), current);
        if (report is null || !current())
        {
            stop.Cancel();
            return;
        }

        var cursor = 0;
        while (current())
        {
            var list = new ListBox
            {
                Name = "FilesComparison", ItemsSource = report.Changes, SelectedIndex = report.Changes.Length == 0 ? -1 : cursor
            };
            AutomationProperties.SetName(list, "Differences");
            var close = Button("Close");
            close.IsCancel = true;
            var before = Button("Preview left");
            var after = Button("Preview right");
            var heading = Label($"Left    {left}\nRight  {right}\n\n{report.Changes.Length:N0} differences  ·  " +
                $"{report.Same:N0} matching entries  ·  Names, types, sizes and dates only");
            var details = Label(report.Changes.Length == 0 ? "No metadata differences." : "");
            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right,
                Children = { before, after, close }
            };
            var foot = new StackPanel { Spacing = 8, Children = { details, buttons } };
            DockPanel.SetDock(heading, Dock.Top);
            DockPanel.SetDock(foot, Dock.Bottom);
            var dialog = new Window
            {
                Title = "Compare folders", Width = 720, Height = 500,
                Content = new DockPanel { Margin = new Thickness(16), Children = { heading, foot, list } }
            };
            void Update()
            {
                var item = list.SelectedItem as FolderComparison.Change;
                before.IsEnabled = item?.Left is { Folder: false };
                after.IsEnabled = item?.Right is { Folder: false };
                if (item is not null) details.Text = $"Left    {Describe(item.Left)}\nRight  {Describe(item.Right)}";
            }
            void Pick(string root, LocalTree.Item? item)
            {
                if (item is { Folder: false }) dialogs.Close(dialog, Path.Combine(root, item.Relative));
            }
            list.SelectionChanged += (_, _) => Update();
            Update();
            before.Click += (_, _) => Pick(left, (list.SelectedItem as FolderComparison.Change)?.Left);
            after.Click += (_, _) => Pick(right, (list.SelectedItem as FolderComparison.Change)?.Right);
            close.Click += (_, _) => dialogs.Close(dialog);
            var path = await dialogs.ShowAsync<string?>(dialog, () =>
            {
                if (list.SelectedIndex < 0) close.Focus();
                else { list.ScrollIntoView(list.SelectedIndex); list.Focus(); }
            });
            if (path is null || !current()) return;
            cursor = list.SelectedIndex;
            await QuickLook.ShowAsync(dialogs, path, current);
        }
    }

    private Button Button(string label) => WorkspaceButtonStyle.CreateThemed(label, WorkspaceButtonVariant.Secondary, dialogs.Theme);

    private TextBlock Label(string text) => new()
    {
        Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Brush.Parse(dialogs.Theme.Text),
        Margin = new Thickness(0, 6)
    };

    private static string Describe(LocalTree.Item? item) => item switch
    {
        null => "Missing",
        { Folder: true } => "Folder",
        _ => $"{item.Size:N0} bytes  ·  {item.ModifiedUtc.ToLocalTime():G}"
    };
}
