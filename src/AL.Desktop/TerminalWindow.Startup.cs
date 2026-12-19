using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    internal static TerminalWindow StartupWindow()
    {
        var window = new TerminalWindow();
        window.Opened += async (_, _) => await window.ResumeLastAsync();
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

    internal static bool StartupEnabled => File.Exists(WorkspaceStorage.StartupMarker());

    internal static void SetStartup(bool enabled)
    {
        var path = WorkspaceStorage.StartupMarker();
        if (!enabled) File.Delete(path);
        else using (new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read)) { }
    }

    internal async Task ResumeLastAsync()
    {
        bool Empty() => !closing && tabs.Views.Count == 0 && !tools.IsVisible && !openingWorkspace && !splitting;
        try
        {
            var id = await Task.Run(() => StartupEnabled ? WorkspaceStorage.Open().LastSavedWorkspace() : null);
            if (id is null || !Empty()) return;
            var result = await OpenCatalogEntryAsync(id.Value, false);
            if (!Empty()) return;
            if (FindOpenWorkspace(id.Value, false) is not { } target)
            {
                controller.SetMessage(result);
                return;
            }
            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop &&
                desktop.MainWindow == this) desktop.MainWindow = target;
            Close();
        }
        catch (Exception e) when (IsMainSnapshotFailure(e) || e is TimeoutException or OperationCanceledException)
        {
            if (!closing) controller.SetMessage("Could not resume the last session. Open Session Manager to choose a layout.");
        }
    }
}
