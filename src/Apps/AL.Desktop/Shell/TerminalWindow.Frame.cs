using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;

namespace AL.Desktop;

// The sessions of one frame look like one window with tabs. Each has a window of its own, and one of them shows.
internal sealed partial class TerminalWindow
{
    private SessionFrame<TerminalWindow> frame = null!;
    // The person closes the window with all its sessions, not only the session that shows.
    private bool closesFrame;

    /// <summary>The window that the person sees where this session lives.</summary>
    internal TerminalWindow ShownInFrame => frame.Shown ?? this;

    public bool IsShownInFrame => ReferenceEquals(ShownInFrame, this);

    /// <summary>Shows a new window, as the next session of the frame of another one when that is given.</summary>
    /// <param name="ownPlace">The window opens where its saved layout says, and not where the other one is.</param>
    private void ShowBeside(TerminalWindow? neighbour, bool ownPlace = false)
    {
        if (neighbour is null || neighbour.closing)
        {
            Show();
            return;
        }
        if (!ownPlace) WindowExchange.Prepare(this, neighbour.ShownInFrame);
        frame = neighbour.frame;
        var replaced = frame.Show(this);
        Show();
        Exchange(replaced, ownPlace);
    }

    /// <summary>Brings the session to the person: shown in its frame, not minimized, and active.</summary>
    internal void BringForward()
    {
        if (closing) return;
        Exchange(frame.Show(this), ownPlace: false);
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        CloseReplacedInFrame();
    }

    private void Exchange(TerminalWindow? replaced, bool ownPlace)
    {
        if (replaced is null) return;
        if (ownPlace) WindowExchange.Hide(replaced);
        else WindowExchange.Replace(replaced, this);
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop &&
            desktop.MainWindow == replaced) desktop.MainWindow = this;
        RefreshSessionTabs();
    }

    /// <summary>Used by the exchange. Full screen remembers the state that it returns to.</summary>
    internal void TakeState(WindowState state)
    {
        if (WindowState == state) return;
        if (state == WindowState.FullScreen) WindowState = chromeState.ToggleFullScreen(WindowState);
        else WindowState = state;
    }

    // A window without a screen has no tab, so nobody could return to it.
    private void CloseReplacedInFrame()
    {
        foreach (var window in frame.Members.ToArray())
            if (window != this && !window.firstScreenPending && window.budgetWindow is null &&
                ((IWorkspaceWindow)window).CanBeReplaced) window.Close();
    }

    private void LeaveFrame()
    {
        if (frame.Remove(this) is not { } next) return;
        WindowExchange.Replace(this, next);
        next.Activate();
        next.RestoreWorkspaceFocus();
        next.RefreshSessionTabs();
    }

    private bool CanLeaveFrame => !closing && !Phases.IsRestoringLayout &&
        frame.Members.Count(window => !window.closing) > 1;

    /// <summary>Gives the session a window of its own.</summary>
    internal void MoveToOwnFrame()
    {
        if (!CanLeaveFrame) return;
        LeaveFrame();
        frame = new(this);
        WindowExchange.Show(this);
        Activate();
        RestoreWorkspaceFocus();
        RefreshSessionTabs();
    }

    /// <summary>The close button of the window, Alt+F4 and the command: every session of the frame closes.</summary>
    protected override void RequestClose()
    {
        closesFrame = true;
        Close();
    }

    // The session that shows closes last, so that the next start opens it.
    private async Task CloseFrameAsync()
    {
        if (closesFrame)
            await Task.WhenAll(frame.Members.Where(window => window != this).ToArray()
                .Select(window => window.lifecycle.CloseAsync()));
        else if (!Phases.SystemShutsDown) LeaveFrame();
    }
}
