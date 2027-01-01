namespace AL.Desktop;

// What other parts still ask the window about its place on the desktop.
internal sealed partial class TerminalWindow
{
    private readonly WindowPlace place;

    /// <summary>The window that the person sees where this session lives.</summary>
    internal TerminalWindow ShownInFrame => (TerminalWindow)place.ShownWindow;
    public bool IsShownInFrame => place.IsShown;

    private bool closesFrame
    {
        get => place.ClosesAll;
        set => place.ClosesAll = value;
    }

    private IReadOnlyList<TerminalWindow> FrameMembers => [.. place.Sessions.Select(session => ((Self)session).Window)];

    private void ShowBeside(TerminalWindow? neighbour, bool ownPlace = false) => place.ShowBeside(neighbour?.place, ownPlace);
    internal void BringForward() => place.BringForward();
    private void CloseReplacedInFrame() => place.CloseReplaced();
    internal void MoveToOwnFrame() => place.MoveToOwn();

    /// <summary>The close button of the window, Alt+F4 and the command: every session of the place closes.</summary>
    protected override void RequestClose()
    {
        place.ClosesAll = true;
        Close();
    }
}
