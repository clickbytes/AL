using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;

namespace AL.Desktop;

/// <summary>One window in the frame that it shares with the windows of other sessions.</summary>
/// <param name="view">The window itself.</param>
/// <param name="session">The same window for the code of others.</param>
/// <param name="close">Closes the window without a question and ends with its cleanup.</param>
/// <param name="replaceable">Whether it is empty and nothing is about to fill it.</param>
internal sealed class WindowPlace(Window view, IOpenWindow session, WindowPhases phases, Func<Task> close,
    Func<bool> replaceable, IRedraw redraw) : IWindowPlace
{
    private SessionFrame<WindowPlace>? shared;
    private WindowState beforeFullScreen;

    // A window begins in a frame of its own.
    private SessionFrame<WindowPlace> Frame => shared ??= new(this);
    private WindowPlace Shown => Frame.Shown ?? this;

    public IReadOnlyList<IOpenWindow> Sessions => [.. Frame.Members.Select(place => place.Session)];
    public bool IsShown => ReferenceEquals(Shown, this);
    public Window ShownWindow => Shown.View;
    public bool ClosesAll { get; set; }
    public bool CanLeave => !phases.IsClosing && !phases.IsRestoringLayout &&
        Frame.Members.Count(place => !place.Closing) > 1;

    internal Window View => view;
    private IOpenWindow Session => session;
    private IRedraw Redraw => redraw;
    private bool Closing => phases.IsClosing;
    private bool CanBeReplaced => replaceable();
    private Task CloseOwnAsync() => close();

    /// <summary>Shows a new window, as the next session in the frame of another one when that is given.</summary>
    /// <param name="keepsPosition">The window opens where its saved layout says, and not where the other one is.</param>
    internal void ShowBeside(WindowPlace? neighbour, bool keepsPosition = false)
    {
        if (neighbour is null || neighbour.Closing)
        {
            view.Show();
            return;
        }
        if (!keepsPosition) WindowExchange.Prepare(this, neighbour.Shown);
        shared = neighbour.Frame;
        var replaced = Frame.Show(this);
        view.Show();
        Exchange(replaced, keepsPosition);
    }

    public void BringForward()
    {
        if (Closing) return;
        Exchange(Frame.Show(this), keepsPosition: false);
        if (view.WindowState == WindowState.Minimized) view.WindowState = WindowState.Normal;
        view.Activate();
        CloseReplaced();
    }

    private void Exchange(WindowPlace? replaced, bool keepsPosition)
    {
        if (replaced is null) return;
        if (keepsPosition) WindowExchange.Hide(replaced.View);
        else WindowExchange.Replace(replaced, this);
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop &&
            desktop.MainWindow == replaced.View) desktop.MainWindow = view;
        redraw.Sessions();
    }

    public void CloseReplaced()
    {
        foreach (var place in Shown.Frame.Members.ToArray())
            if (place != Shown && place.CanBeReplaced) place.View.Close();
    }

    private void Leave()
    {
        if (Frame.Remove(this) is not { } next) return;
        WindowExchange.Replace(this, next);
        next.View.Activate();
        next.Session.Navigator.RestoreFocus();
        next.Redraw.Sessions();
    }

    public void MoveToOwn()
    {
        if (!CanLeave) return;
        Leave();
        shared = new(this);
        WindowExchange.Show(view);
        view.Activate();
        session.Navigator.RestoreFocus();
        redraw.Sessions();
    }

    /// <summary>
    /// Takes the window out when it closes. When all close, this one is the last, so that the next start opens it.
    /// </summary>
    internal async Task CloseAsync()
    {
        if (ClosesAll)
            await Task.WhenAll(Frame.Members.Where(place => place != this).ToArray()
                .Select(place => place.CloseOwnAsync()));
        else if (!phases.SystemShutsDown) Leave();
    }

    internal void ToggleFullScreen() => TakeState(
        view.WindowState == WindowState.FullScreen ? beforeFullScreen : WindowState.FullScreen);

    /// <summary>Full screen remembers the state that it returns to.</summary>
    internal void TakeState(WindowState state)
    {
        if (view.WindowState == state) return;
        if (state == WindowState.FullScreen) beforeFullScreen = view.WindowState;
        view.WindowState = state;
    }
}
