using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private Guid? startupRecoveryWorkspace;

    internal static TerminalWindow StartupWindow()
    {
        var window = new TerminalWindow { firstScreenPending = true };
        window.Opened += async (_, _) =>
        {
            await window.ResumeLastAsync();
            window.firstScreenPending = false;
            window.QueueHome();
        };
        return window;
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
        bool Canceled() => closing || !IsVisible || tabs.Views.Count != 0 || Phases.IsRearranging || tools.Current is not (null or WorkspaceToolHost.HomePage) ||
            palette.IsVisible || alcPanel.IsVisible || search.IsVisible || AlDialogHost.For(this).IsOpen;
        if (openingWorkspace || Canceled()) return;
        try
        {
            using var checking = statusBar.Activity.Begin("Checking last session…");
            var decision = await Task.Run(() => WorkspaceStartup.Resolve(StartupEnabled));
            if (decision.WorkspaceId is not Guid id || openingWorkspace || Canceled()) return;
            checking.Message = "Opening last session…";
            if (decision.Action == WorkspaceStartupAction.Recover)
            {
                Notify("No saved layout for the last session. Choose a session on the Sessions page.", NoticeSeverity.Warning);
                // Opening the tool synchronously starts the catalog's first refresh.
                startupRecoveryWorkspace = id;
                try { await OpenSessionCatalogAsync(); }
                finally { startupRecoveryWorkspace = null; }
                return;
            }
            var result = await OpenCatalogEntryAsync(id, Canceled);
            if (openingWorkspace || Canceled()) return;
            if (FindOpenWorkspace(id) is not { } target)
            {
                Notify(result, NoticeSeverity.Warning);
                return;
            }
            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop &&
                desktop.MainWindow == this) desktop.MainWindow = target;
            Close();
        }
        // Says why the saved data was refused, for example another database format.
        catch (InvalidDataException e)
        {
            if (!openingWorkspace && !Canceled()) Notify(e.Message, NoticeSeverity.Failure);
        }
        catch (Exception e) when (IsMainSnapshotFailure(e) || e is TimeoutException or OperationCanceledException)
        {
            if (!openingWorkspace && !Canceled())
                Notify("Could not reopen the last session. Choose it on the Sessions page.", NoticeSeverity.Failure);
        }
    }
}
