using System.Reflection;
using AL.Desktop;
using AL.Session.Contracts;
using Avalonia.Controls;
using Avalonia.Threading;

/// <summary>
/// The window that the navigation checks and the checks of every scale share. It opens when a check first asks for it,
/// and again after <see cref="Discard"/>.
/// </summary>
internal sealed class SharedWindow
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private bool hasSessions;

    internal TerminalWindow? Current { get; private set; }

    internal SessionInfo[] Sessions { get; } =
    [
        new(Guid.NewGuid(), "powershell", 10001, 1, 1, true, false),
        new(Guid.NewGuid(), "pwsh", 10002, 1, 1, true, false),
        new(Guid.NewGuid(), "cmd", 10003, 1, 1, true, false)
    ];

    /// <summary>A diagnostic window of the smallest usual size, on the screen.</summary>
    internal static TerminalWindow Create()
    {
        var window = new TerminalWindow(diagnostic: true) { Width = 740, Height = 440 };
        window.Show();
        return window;
    }

    internal TerminalWindow Open()
    {
        if (Current is { } open) return open;
        Current = Create();
        Dispatcher.UIThread.RunJobs();
        return Current;
    }

    /// <summary>The window with three sessions, each on a screen of its own, none of them attached.</summary>
    internal TerminalWindow OpenWithSessions()
    {
        var window = Open();
        if (hasSessions) return window;
        foreach (var session in Sessions)
        {
            var pane = ConnectedFixture.ShowScreen(window, session, Sessions);
            ConnectedFixture.SetCurrent(pane.Controller, null);
            ConnectedFixture.Changed(pane.Controller);
        }
        Dispatcher.UIThread.RunJobs();
        hasSessions = true;
        return window;
    }

    internal void Discard()
    {
        var window = Current;
        Current = null;
        hasSessions = false;
        window?.Close();
        Dispatcher.UIThread.RunJobs();
    }
}
