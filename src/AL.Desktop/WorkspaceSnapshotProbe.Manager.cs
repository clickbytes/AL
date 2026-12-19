using AL.Workspaces;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;

namespace AL.Desktop;

internal static partial class WorkspaceSnapshotProbe
{
    private static async Task CheckManagerAsync(TerminalWindow window, string path, CancellationToken token)
    {
        Require(!TerminalWindow.StartupEnabled, "SM startup initially disabled");
        var manager = window.ShowManagerAsync(() => Task.FromResult<HostEntry[]>([
            new(window.Controller.OwnerProcessId, "Current", [], true),
            new(1320, "Release · 0ac932b5", [1104, 1172, 2220], true),
            new(4500, "Earlier build", [4568], false)
        ]));
        await WaitAsync(() => window.OwnedWindows.Any(w => w.Title == "Session Manager"), "SM dialog", token);
        var dialog = window.OwnedWindows.Single(w => w.Title == "Session Manager");
        dialog.UpdateLayout();
        Require(FindButton(dialog, "Open host").IsEnabled && !FindButton(dialog, "Unavailable").IsEnabled &&
            FindButton(dialog, "All terminals").IsEnabled, "SM host actions");
        var toggle = Named<CheckBox>(dialog, "ResumeOnStartup");
        toggle.IsChecked = true;
        toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(TerminalWindow.StartupEnabled, "SM startup enabled");
        PreviewProbe.Capture(dialog, Path.ChangeExtension(path, "manager.png"));
        Click(FindButton(dialog, "Close"));
        await manager;
    }

    private static async Task CheckStartupAsync(WorkspaceSnapshot snapshot, CancellationToken token)
    {
        var lifetime = (IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!;
        var launcher = TerminalWindow.StartupWindow();
        TerminalWindow? Restored() => lifetime.Windows.OfType<TerminalWindow>()
            .FirstOrDefault(w => w.Workspace.Id == snapshot.Info.WorkspaceId && w.IsVisible);
        try
        {
            launcher.Show();
            await WaitAsync(() => !launcher.IsVisible && Restored() is { } w && Panes(w).Count == 5 &&
                Panes(w).All(IsOwnerChangedPlaceholder), "SM automatic startup after host change", token);
            RequireResumedLayout(Restored()!.CaptureMainWindow(), snapshot.Windows.Single(), "SM startup");
        }
        finally
        {
            TerminalWindow.SetStartup(false);
            if (Restored() is { } restored) await CloseAsync(restored);
            await CloseAsync(launcher);
        }
    }
}
