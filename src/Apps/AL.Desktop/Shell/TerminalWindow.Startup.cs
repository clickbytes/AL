using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private Guid? startupRecoveryWorkspace;

    internal static TerminalWindow StartupWindow()
    {
        var window = new TerminalWindow();
        window.Opened += async (_, _) =>
        {
            await window.ResumeLastAsync();
            if (!window.closing && window.IsVisible && window.tabs.Views.Count == 0 &&
                !window.openingWorkspace && !window.splitting && !window.tools.IsVisible &&
                !window.palette.IsVisible && !window.alcPanel.IsVisible &&
                !AlDialogHost.For(window).IsOpen)
                await window.tools.OpenAsync(WorkspaceToolHost.HomePage);
        };
        return window;
    }

    internal static TerminalWindow HostWindow()
    {
        var window = new TerminalWindow();
        window.Opened += (_, _) => window.ShowLocalTerminals();
        return window;
    }

    private void ShowLocalTerminals()
    {
        tools.ReturnToTerminal();
        if (!sidebar.IsVisible) ToggleOverview();
        sessionOverview?.ShowTerminals();
    }

    internal static bool StartupEnabled => !File.Exists(WorkspaceStorage.StartupMarker());

    internal static void SetStartup(bool enabled)
    {
        var path = WorkspaceStorage.StartupMarker();
        if (enabled) File.Delete(path);
        else using (new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read)) { }
    }

    internal async Task ResumeLastAsync()
    {
        bool Canceled() => closing || !IsVisible || tabs.Views.Count != 0 || splitting || tools.IsVisible ||
            palette.IsVisible || alcPanel.IsVisible || search.IsVisible || AlDialogHost.For(this).IsOpen;
        if (openingWorkspace || Canceled()) return;
        try
        {
            var decision = await Task.Run(() => WorkspaceStartup.Resolve(StartupEnabled));
            if (decision.WorkspaceId is not Guid id || openingWorkspace || Canceled()) return;
            if (decision.Action == WorkspaceStartupAction.Recover)
            {
                controller.SetMessage("No saved layout for the last session. Choose Saved layouts or another session.");
                // Opening the tool synchronously starts the catalog's first refresh.
                startupRecoveryWorkspace = id;
                try { await OpenSessionCatalogAsync(); }
                finally { startupRecoveryWorkspace = null; }
                return;
            }
            var result = await OpenCatalogEntryAsync(id, false, Canceled);
            if (openingWorkspace || Canceled()) return;
            if (FindOpenWorkspace(id, false) is not { } target)
            {
                controller.SetMessage(result);
                return;
            }
            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop &&
                desktop.MainWindow == this) desktop.MainWindow = target;
            Close();
        }
        // Says why the saved data was refused, for example another database format.
        catch (InvalidDataException e)
        {
            if (!openingWorkspace && !Canceled()) controller.SetMessage(e.Message);
        }
        catch (Exception e) when (IsMainSnapshotFailure(e) || e is TimeoutException or OperationCanceledException)
        {
            if (!openingWorkspace && !Canceled())
                controller.SetMessage("Could not resume the last session. Open Session Manager to choose a layout.");
        }
    }
}
