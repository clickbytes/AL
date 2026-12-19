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
        close.Click += (_, _) => CloseAlDialog(dialog);
        var startup = new CheckBox { Content = "Reopen the last workspace when AL starts", Foreground = Text,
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
            CliText("Free terminals are ready for input. A terminal in use elsewhere opens read-only.", Muted),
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
            button.Click += (_, _) => CloseAlDialog(dialog, command);
            return button;
        }
        var hosts = new HostListPresenter(load, entry => HostBrowser.OpenAsync(entry.Pid, entry.StartUtcTicks));
        IReadOnlyList<HostEntry>? displayed = null;
        int? displayedHost = null;
        void Render(HostListState state)
        {
            if (closing || !IsAlDialogOpen(dialog)) return;
            if (state.Opened)
            {
                CloseAlDialog(dialog);
                return;
            }
            rows.IsEnabled = refresh.IsEnabled = !state.Busy;
            info.Text = state.Message;
            if (ReferenceEquals(displayed, state.Entries) && displayedHost == controller.OwnerProcessId) return;
            displayedHost = controller.OwnerProcessId;
            displayed = state.Entries;
            rows.Children.Clear();
            foreach (var (entry, current, action, title, terminals) in state.Rows(controller.OwnerProcessId))
            {
                var row = new DockPanel { Margin = new Thickness(0, 5) };
                var open = ButtonFor(action);
                open.IsEnabled = current || entry.CanOpen;
                open.Click += (_, _) =>
                {
                    if (closing || !IsAlDialogOpen(dialog) || hosts.State.Busy ||
                        !hosts.State.Entries.Any(e => ReferenceEquals(e, entry))) return;
                    if (current != (entry.Pid == controller.OwnerProcessId)) _ = hosts.ReloadAsync();
                    else if (current)
                        CloseAlDialog(dialog, (Func<Task>)(() => { ShowLocalTerminals(); return Task.CompletedTask; }));
                    else _ = hosts.OpenAsync(entry);
                };
                DockPanel.SetDock(open, Dock.Right);
                row.Children.Add(open);
                var name = Label(title, 13,
                    current ? Accent : Text, FontWeight.SemiBold);
                ToolTip.SetTip(name, entry.Label);
                row.Children.Add(new StackPanel { Spacing = 3, Margin = new Thickness(0, 0, 12, 0), Children =
                {
                    name, CliText(terminals, Muted)
                } });
                rows.Children.Add(new Border { BorderBrush = ThemeBorder, BorderThickness = new Thickness(0,0,0,1), Child = row });
            }
        }
        hosts.Changed += Render;
        refresh.Click += (_, _) => _ = hosts.ReloadAsync();
        Func<Task>? selected;
        try { selected = await ShowAlDialogAsync<Func<Task>?>(dialog, () => _ = hosts.ReloadAsync()); }
        finally { hosts.Dispose(); }
        if (!closing && selected is not null) await selected();
    }
}
