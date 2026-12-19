using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private MenuItem ManagerItem()
    {
        var item = new MenuItem { Header = "Session Manager" };
        item.Click += async (_, _) => await ShowManagerAsync();
        return item;
    }

    private Task ShowManagerAsync() => ShowManagerAsync(HostBrowser.ListAsync);

    internal async Task ShowManagerAsync(Func<Task<HostEntry[]>> load)
    {
        if (closing) return;
        var rows = new StackPanel { Spacing = 6 };
        var body = new StackPanel { Spacing = 12, Margin = new Thickness(20) };
        var dialog = CliDialog("Session Manager", 640, new ScrollViewer { Content = body });
        dialog.Height = 560;
        dialog.CanResize = true;
        var info = CliText("Checking available hosts…", Muted);
        var refresh = ButtonFor("Refresh");
        var close = ButtonFor("Close");
        close.IsCancel = true;
        close.Click += (_, _) => dialog.Close();
        var startup = new CheckBox { Content = "Reopen the last saved session when AL starts", Foreground = Text,
            Name = "ResumeOnStartup" };
        try { startup.IsChecked = StartupEnabled; }
        catch (Exception e) when (IsMainSnapshotFailure(e)) { startup.IsEnabled = false; }
        startup.Click += (_, _) =>
        {
            try { SetStartup(startup.IsChecked == true); }
            catch (Exception e) when (IsMainSnapshotFailure(e))
            {
                startup.IsChecked = startup.IsChecked != true;
                info.Text = "Could not save your startup preference.";
            }
        };
        var header = new DockPanel();
        DockPanel.SetDock(refresh, Dock.Right);
        header.Children.Add(refresh);
        header.Children.Add(Label("Session Manager", 20, Text, FontWeight.SemiBold));
        var actions = new WrapPanel { ItemSpacing = 8, LineSpacing = 6 };
        actions.Children.Add(Choose("Browse sessions", OpenSessionCatalogAsync));
        actions.Children.Add(Choose("Recovery…", ShowSessionRecoveryAsync));
        actions.Children.Add(Choose("Projects & budgets…", OpenBudgetsAsync));
        body.Children.AddRange(new Control[] {
            header, WorkspaceStyle.SectionHeading("Saved sessions", Accent), actions, startup,
            CliText("Live terminals reopen read-only. Missing terminals wait for you to start a new shell.", Muted),
            WorkspaceStyle.SectionHeading("Hosts in this checkout", Accent), info,
            new ScrollViewer { Content = rows, Height = 216 }, CliActions(close)
        });
        Button ButtonFor(string caption)
        {
            var button = ActionButton(caption);
            WorkspaceStyle.OutlineAction(button, Text, ThemeBorder);
            return button;
        }
        Button Choose(string caption, Func<Task> command)
        {
            var button = ButtonFor(caption);
            button.Click += (_, _) => dialog.Close(command);
            return button;
        }
        async Task ReloadAsync()
        {
            refresh.IsEnabled = false;
            info.Text = "Checking available hosts…";
            rows.Children.Clear();
            try
            {
                var entries = await load();
                info.Text = entries.Length == 0 ? "No hosts found for this Windows login." :
                    $"{entries.Length} hosts   ·   {entries.Sum(e => e.Shells.Length)} terminals   ·   Open host launches its matching Desktop.";
                foreach (var entry in entries.OrderByDescending(e => e.Pid == controller.OwnerProcessId).ThenBy(e => e.Pid))
                {
                    bool current = entry.Pid == controller.OwnerProcessId;
                    var row = new DockPanel { Margin = new Thickness(0, 5) };
                    var open = ButtonFor(current ? "All terminals" : entry.CanOpen ? "Open host" : "Unavailable");
                    open.IsEnabled = current || entry.CanOpen;
                    open.Click += async (_, _) =>
                    {
                        if (current)
                        {
                            dialog.Close((Func<Task>)(() => { ShowLocalTerminals(); return Task.CompletedTask; }));
                            return;
                        }
                        rows.IsEnabled = refresh.IsEnabled = false;
                        info.Text = $"Checking host {entry.Pid}…";
                        try
                        {
                            await HostBrowser.OpenAsync(entry.Pid);
                            if (dialog.IsVisible) dialog.Close();
                        }
                        catch (Exception e) { info.Text = "Host could not be opened. Refresh and retry. " + e.Message; }
                        finally { rows.IsEnabled = refresh.IsEnabled = true; }
                    };
                    DockPanel.SetDock(open, Dock.Right);
                    row.Children.Add(open);
                    var name = Label($"Host {entry.Pid}   ·   {(current ? "This window" : entry.Label)}", 13,
                        current ? Accent : Text, FontWeight.SemiBold);
                    ToolTip.SetTip(name, entry.Label);
                    row.Children.Add(new StackPanel { Spacing = 3, Margin = new Thickness(0, 0, 12, 0), Children =
                    {
                        name, CliText(entry.Shells.Length == 0 ? "No running terminals" :
                            $"Terminal PIDs   {string.Join("  ·  ", entry.Shells)}", Muted)
                    } });
                    rows.Children.Add(new Border { BorderBrush = ThemeBorder, BorderThickness = new Thickness(0,0,0,1), Child = row });
                }
            }
            catch (Exception e) { info.Text = "Host list unavailable. " + e.Message; }
            finally { refresh.IsEnabled = true; }
        }
        dialog.Opened += async (_, _) => await ReloadAsync();
        refresh.Click += async (_, _) => await ReloadAsync();
        var selected = await dialog.ShowDialog<Func<Task>?>(this);
        if (!closing && selected is not null) await selected();
    }
}
