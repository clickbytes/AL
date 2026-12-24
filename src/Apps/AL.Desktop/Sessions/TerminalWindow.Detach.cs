using AL.Workspaces;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private bool confirmingDetach;
    internal bool ConfirmingDetach => confirmingDetach;

    private async Task<bool> CanDetachScreenAsync(Guid viewId)
    {
        if (closing || confirmingDetach || splitting || restoringMainSnapshot || importingScreen ||
            tabs.FindView(viewId) is not { } target) return false;
        if (tabs.Views.Count > 1 || HasAnotherScreen()) return true;

        var generation = controller.Generation;
        var layout = layouts.GetValueOrDefault(viewId);
        confirmingDetach = true;
        try
        {
            if (!await ConfirmAsync("Detach last screen?",
                "Save this session before detaching its last screen? The terminals will keep running.", "Save and detach", ConfirmationKind.Neutral) ||
                !Unchanged()) return false;
            var result = await SaveMainSnapshotAsync(WorkspaceSnapshotKind.Automatic, null);
            if (result.Id is null)
            {
                Notify(result.Message, result.Message.StartsWith("Could not", StringComparison.Ordinal)
                    ? NoticeSeverity.Failure : NoticeSeverity.Warning);
                return false;
            }
            return Unchanged();
        }
        finally { confirmingDetach = false; }

        bool Unchanged() => !closing && !splitting && !restoringMainSnapshot && !importingScreen &&
            controller.Generation == generation && !controller.Busy && tabs.Views.Count == 1 &&
            tabs.FindView(viewId) == target && layouts.GetValueOrDefault(viewId) == layout;

        bool HasAnotherScreen() => Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime &&
            lifetime.Windows.OfType<TerminalWindow>().Any(w => w != this && w.Workspace.Id == Workspace.Id &&
                !w.closing && !w.restoringMainSnapshot && w.tabs.Views.Count > 0);
    }
}
