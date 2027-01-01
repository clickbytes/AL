using Avalonia.Controls;

namespace AL.Desktop;

/// <summary>Only ask to cancel running copies after the person agreed to close the frame.</summary>
internal sealed class CloseQuestions(SessionController host, WindowPhases phases, IWindowPlace place,
    IDialogs dialogs, INotices notices)
{
    internal static bool NeedsNotice(bool shutdown, int running, Func<bool> last, Func<bool> silenced) =>
        !shutdown && running > 0 && last() && !silenced();

    internal async Task<bool> ConfirmAsync(Window owner, Func<bool>? last, Func<IReadOnlyList<Window>> members,
        Func<IEnumerable<FileCopies>> copies, CancellationToken systemShutsDown)
    {
        var running = host.Sessions.Count(session => !session.Exited);
        var ask = NeedsNotice(phases.SystemShutsDown, running,
            last ?? (() => RunningTerminalsNotice.IsLastWindow(owner, place.ClosesAll ? members() : [])),
            () => RunningTerminalsNotice.Silenced);
        var closes = !ask || await RunningTerminalsNotice.ShowAsync(owner, dialogs.Theme, running,
            (text, severity) => notices.Post(text, severity), systemShutsDown);
        closes = closes && await CopyCloseQuestion.AllowsAsync(owner, dialogs.Theme, copies(), systemShutsDown);
        if (!closes) place.ClosesAll = false;
        return closes;
    }
}
