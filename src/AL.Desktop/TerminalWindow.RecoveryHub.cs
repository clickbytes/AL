using AL.Workspaces;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private MenuItem RecoveryMenuItem()
    {
        var item = new MenuItem { Header = "Session recovery…" };
        item.Click += async (_, _) => await ShowSessionRecoveryAsync();
        return item;
    }

    internal async Task ShowSessionRecoveryAsync()
    {
        if (closing) return;
        var id = Workspace.Id;
        DateTimeOffset? saved = null;
        SessionHostInventory? host = null;
        try { saved = await Task.Run(() => WorkspaceStorage.Open().LatestCompatible(id)?.Info.CreatedUtc); }
        catch (Exception e) when (RecoveryError(e)) { controller.SetMessage("Could not read the last saved layout."); }
        try { host = await controller.ReadSessionHostInventoryAsync(CancellationToken.None); }
        catch (Exception e) when (RecoveryError(e)) { /* Keep saved actions available offline. */ }
        if (closing || Workspace.Id != id) return;
        if (host is not null && !host.IsCurrent(controller)) host = null;
        var snapshot = CaptureMainWindow();
        var links = snapshot?.Tabs.SelectMany(tab => PaneWorkspaceSnapshotMapper.EnumeratePanes(tab.Root))
            .Select(pane => pane.Session).OfType<WorkspaceSessionLink>().Distinct().ToArray() ?? [];
        var previous = host is null ? 0 : links.Count(link => link.OwnerGeneration != host.Generation);
        var reachable = host is null ? 0 : links.Count(link => link.OwnerGeneration == host.Generation &&
            host.Sessions.Any(s => !s.Exited && s.Id == link.SessionId));
        var heading = CliText(Workspace.DisplayName ?? "Session recovery", Text);
        heading.FontWeight = FontWeight.SemiBold;
        heading.FontSize = 19;
        var close = ActionButton("Close");
        close.IsCancel = true;
        var stack = new StackPanel { Spacing = 9, Margin = new Thickness(20) };
        var dialog = CliDialog("Session recovery", 560, stack);
        dialog.SizeToContent = SizeToContent.Height;
        close.Click += (_, _) => dialog.Close();
        Button Choice(string label, Func<Task> action, bool enabled = true)
        {
            var button = ActionButton(label);
            WorkspaceStyle.OutlineAction(button, Text, ThemeBorder);
            button.IsEnabled = enabled;
            button.Click += (_, _) => dialog.Close(action);
            return button;
        }
        void Section(string title, string description, params Control[] children)
        {
            stack.Children.Add(WorkspaceStyle.SectionHeading(title, Accent));
            stack.Children.Add(CliText(description, Muted));
            var actions = new WrapPanel { ItemSpacing = 8, LineSpacing = 6 };
            actions.Children.AddRange(children);
            stack.Children.Add(actions);
        }
        stack.Children.Add(heading);
        stack.Children.Add(CliText(saved is { } time ? $"Last saved layout · {time.LocalDateTime:g}" :
            "No compatible layout in this local catalog", Muted));
        var summary = CliText(host is null ? "Host unavailable · live state unknown" :
            $"Host PID {host.ProcessId}   ·   {reachable} reachable   ·   {previous} from a previous host   ·   {links.Length - previous - reachable} missing", Text);
        summary.Name = "RecoveryHostSummary";
        stack.Children.Add(summary);
        if (previous > 0)
        {
            stack.Children.Add(CliText("The previous host may still be running. Before starting new shells, check earlier builds from the checkout in PowerShell.", ThemeAlert));
            stack.Children.Add(new TextBox
            {
                IsReadOnly = true, AcceptsReturn = true, FontFamily = new FontFamily("Consolas"),
                Text = @".\run.ps1 -ListHosts" + Environment.NewLine + @".\run.ps1 -ReconnectHost <PID>"
            });
        }
        Section("Layout and live terminals", "Save screens and panes. Resume attaches to reachable terminals as an observer.",
            Choice("Save layout", SaveMainLayoutAsync, snapshot is not null),
            Choice("Browse sessions", OpenSessionCatalogAsync),
            Choice("Projects & budgets…", OpenBudgetsAsync));
        var screen = displayedTab;
        Section("Start new processes", "Review the folder and optional tool. Starting a shell does not replay previous commands.",
            Choice("Settings…", EditRecoverySettingsAsync),
            Choice("Start screen profiles…", () => RecoverScreenAsync(screen!.Value),
                screen is Guid tab && CanRecoverScreen(tab)),
            Choice("Review saved tool…", ReviewSavedToolAsync, host is not null));
        Section("Text archive", "Optional read-only copy of one terminal. Expires after 24 hours.",
            Choice("Archive text…", ArchiveTerminalAsync, !tools.IsVisible && ActiveController.ActiveWriter is not null &&
                ActiveTerminal.SearchFrame is { Alternate: false }),
            Choice("View archive", ViewArchiveAsync), Choice("Delete archive…", DeleteArchiveAsync));
        close.HorizontalAlignment = HorizontalAlignment.Right;
        stack.Children.Add(close);
        var action = await dialog.ShowDialog<Func<Task>?>(this);
        if (action is not null && !closing && Workspace.Id == id) await action();
    }
}
