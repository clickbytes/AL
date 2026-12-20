using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private const int HostActionWidth = 160;

    private MenuItem ManagerItem()
    {
        var item = new MenuItem { Header = "Session Manager" };
        item.Click += async (_, _) => await ShowManagerAsync();
        return item;
    }

    private Task ShowManagerAsync() => ShowManagerAsync(HostBrowser.ListAsync);

    internal async Task ShowManagerAsync(Func<Task<HostEntry[]>> load, Func<HostEntry, Task>? launch = null)
    {
        if (closing) return;
        var colors = new ThemeColors(committedTheme);
        var rows = new StackPanel { Spacing = 6 };
        var hostScroll = new ScrollViewer { Name = "SessionManagerHostScroll", Content = rows, Height = 216 };
        var body = new StackPanel { Spacing = 12, Margin = new Thickness(20) };
        var dialog = CliDialog("Session Manager", 640, new ScrollViewer { Content = body });
        dialog.Height = 560;
        dialog.CanResize = true;
        var info = CliText("Checking available hosts…", Muted);
        var refresh = ButtonFor("Refresh");
        WorkspaceButtonStyle.SetIcon(refresh, WorkspaceIcon.Refresh);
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
        if (Workspace.SessionMarkerId is { } marker)
        {
            var caption = WorkspaceMarkerCaption.Format(Workspace.DisplayName ?? "Session", marker,
                committedTheme.Name == "Contrast");
            header.Children.Add(CliText(caption, Muted));
        }
        var actions = new WrapPanel { ItemSpacing = 8, LineSpacing = 6 };
        actions.Children.Add(Choose("Browse sessions", OpenSessionCatalogAsync, WorkspaceIcon.Sessions));
        actions.Children.Add(Choose("Recovery…", ShowSessionRecoveryAsync, WorkspaceIcon.Recovery));
        actions.Children.Add(Choose("Projects & budgets…", OpenBudgetsAsync, WorkspaceIcon.Resources));
        body.Children.AddRange(new Control[] {
            header, WorkspaceStyle.SectionHeading("Saved sessions", Accent), actions, startup,
            CliText("Free terminals are ready for input. A terminal in use elsewhere opens read-only.", Muted),
            WorkspaceStyle.SectionHeading("Hosts in this checkout", Accent), info,
            new ScrollEdgeShadows(hostScroll), CliActions(close)
        });
        Button ButtonFor(string caption)
        {
            var button = WorkspaceButtonStyle.Create(WorkspaceButtonSize.Compact);
            button.Content = caption;
            WorkspaceButtonStyle.ApplyTheme(button, WorkspaceButtonVariant.Secondary, colors,
                ThemeBorder.Color, ThemeAlert.Color);
            return button;
        }
        Button Choose(string caption, Func<Task> command, WorkspaceIcon icon)
        {
            var button = ButtonFor(caption);
            WorkspaceButtonStyle.SetIcon(button, icon);
            button.Click += (_, _) => CloseAlDialog(dialog, command);
            return button;
        }
        var hosts = new HostListPresenter(load, launch ?? (entry => HostBrowser.OpenAsync(entry.Pid, entry.StartUtcTicks)));
        IReadOnlyList<HostEntry>? displayed = null;
        HostIdentity? displayedHost = null;
        HostIdentity LocalHost() => new(controller.OwnerProcessId, controller.OwnerStartedUtcTicks);
        var openButtons = new Dictionary<HostEntry, (Button Button, TextBlock Label, TextBlock Note)>(ReferenceEqualityComparer.Instance);
        static void UpdateRow(HostListRow item, (Button Button, TextBlock Label, TextBlock Note) controls)
        {
            OperationButtonState.SetLabel(controls.Button, item.Action, item.PendingAction, controls.Label);
            controls.Button.IsEnabled = item.OpenEnabled;
            controls.Note.Text = item.Note;
            controls.Note.IsVisible = item.Note is not null;
        }
        void Render(HostListState state)
        {
            if (closing || !IsAlDialogOpen(dialog)) return;
            refresh.IsEnabled = !state.Busy;
            info.Text = state.Message;
            var localHost = LocalHost();
            if (ReferenceEquals(displayed, state.Entries) && displayedHost == localHost)
            {
                foreach (var item in state.Rows(localHost))
                    UpdateRow(item, openButtons[item.Entry]);
                return;
            }
            displayedHost = localHost;
            displayed = state.Entries;
            var scrollOffset = hostScroll.Offset;
            rows.Children.Clear();
            openButtons.Clear();
            foreach (var item in state.Rows(localHost))
            {
                var (entry, current, action, title, terminals) =
                    (item.Entry, item.Current, item.Action, item.Name, item.Terminals);
                var row = new DockPanel { Margin = new Thickness(0, 5) };
                var buttonLabel = new TextBlock { Text = action, TextTrimming = TextTrimming.CharacterEllipsis };
                var note = CliText("", Muted);
                var open = ButtonFor(action);
                open.Width = HostActionWidth;
                open.Content = buttonLabel;
                WorkspaceButtonStyle.SetIcon(open, current ? WorkspaceIcon.Terminal : WorkspaceIcon.Move);
                var controls = (open, buttonLabel, note);
                openButtons[entry] = controls;
                UpdateRow(item, controls);
                open.Click += (_, _) =>
                {
                    if (closing || !IsAlDialogOpen(dialog) || !open.IsEnabled ||
                        !hosts.State.Entries.Any(e => ReferenceEquals(e, entry))) return;
                    if (current != (entry.Identity == LocalHost())) _ = hosts.ReloadAsync();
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
                    name, CliText(terminals, Muted),
                    note
                } });
                rows.Children.Add(new Border { BorderBrush = ThemeBorder, BorderThickness = new Thickness(0,0,0,1), Child = row });
            }
            Dispatcher.UIThread.Post(() =>
            {
                if (!closing && IsAlDialogOpen(dialog) && displayed == state.Entries)
                    hostScroll.Offset = scrollOffset;
            }, DispatcherPriority.Loaded);
        }
        hosts.Changed += Render;
        refresh.Click += (_, _) => _ = hosts.ReloadAsync();
        Func<Task>? selected;
        try { selected = await ShowAlDialogAsync<Func<Task>?>(dialog, () => _ = hosts.ReloadAsync()); }
        finally { hosts.Dispose(); }
        if (!closing && selected is not null) await selected();
    }
}
