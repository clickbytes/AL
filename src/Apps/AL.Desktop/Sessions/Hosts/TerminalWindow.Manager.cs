using Avalonia;
using Avalonia.Controls;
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

    internal async Task ShowManagerAsync()
    {
        if (closing) return;
        var colors = new ThemeColors(committedTheme);
        var body = new StackPanel { Spacing = 12, Margin = new Thickness(20) };
        var dialog = CliDialog("Session Manager", 640, new ScrollViewer { Content = body });
        dialog.SizeToContent = SizeToContent.Height;
        var problem = CliText("", Muted);
        problem.IsVisible = false;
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
                problem.Text = "Could not save your startup preference.";
                problem.IsVisible = true;
            }
        };
        var header = new DockPanel();
        header.Children.Add(Label("Session Manager", 20, Text, FontWeight.SemiBold));
        if (Workspace.SessionMarkerId is { } marker)
        {
            var caption = WorkspaceMarkerCaption.Format(Workspace.DisplayName ?? "Session", marker,
                committedTheme.Name == "Contrast");
            header.Children.Add(CliText(caption, Muted));
        }
        var actions = new WrapPanel { ItemSpacing = 8, LineSpacing = 6 };
        actions.Children.Add(Choose("Browse sessions", OpenSessionCatalogAsync, WorkspaceIcon.Sessions));
        actions.Children.Add(Choose("All terminals", ShowLocalTerminalsAsync, WorkspaceIcon.Terminal));
        actions.Children.Add(Choose("Recovery…", ShowSessionRecoveryAsync, WorkspaceIcon.Recovery));
        actions.Children.Add(Choose("Projects & budgets…", OpenBudgetsAsync, WorkspaceIcon.Resources));
        body.Children.AddRange(new Control[] {
            header, WorkspaceStyle.SectionHeading("Saved sessions", Accent), actions, startup,
            CliText("Free terminals are ready for input. A terminal in use elsewhere opens read-only.", Muted),
            problem, CliActions(close)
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
        var selected = await ShowAlDialogAsync<Func<Task>?>(dialog);
        if (!closing && selected is not null) await selected();
    }

    private Task ShowLocalTerminalsAsync()
    {
        tools.ReturnToTerminal();
        if (!sidebar.IsVisible) ToggleOverview();
        sessionOverview?.ShowTerminals();
        return Task.CompletedTask;
    }
}
