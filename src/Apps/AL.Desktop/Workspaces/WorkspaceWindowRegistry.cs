using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;

namespace AL.Desktop;

internal static class WorkspaceWindowRegistry
{
    internal static IEnumerable<IWorkspaceWindow> OpenWindows() =>
        Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime
            ? lifetime.Windows.OfType<IWorkspaceWindow>() : [];
}
