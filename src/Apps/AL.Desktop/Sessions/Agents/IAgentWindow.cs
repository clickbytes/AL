using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;

namespace AL.Desktop;

/// <summary>A window with terminal panes, as far as agent attention needs to know it.</summary>
internal interface IAgentWindow
{
    /// <summary>The terminal of the active pane while the user can see it in the active window.</summary>
    Guid? ViewedSession { get; }
    bool FlashesForAgents { get; }
    bool Shows(Guid session);
    /// <summary>Ask for attention on the taskbar button that represents this window.</summary>
    void FlashForAgent();
}

internal static class AgentWindows
{
    /// <summary>The open windows, the main window first.</summary>
    internal static IReadOnlyList<IAgentWindow> Open() =>
        Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime
            ? [.. lifetime.Windows.OfType<IAgentWindow>().OrderByDescending(window => ReferenceEquals(window, lifetime.MainWindow))]
            : [];
}
