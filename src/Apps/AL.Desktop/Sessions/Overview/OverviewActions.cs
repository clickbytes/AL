using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>One action at a time, with the original terminal identity checked again after confirmation.</summary>
internal sealed class OverviewActions(IOpenWindows windows, IWindowLife life, SessionController controller,
    IActivePane active, IPanes panes, IDialogs dialogs, INotices notices)
{
    private bool overviewActionPending;

    internal async Task RunAsync(SessionOverviewRow row, OverviewAction action, Func<Guid, Task> show,
        Func<Task> endActive)
    {
        var target = row.Target;
        bool Current() => !life.Ending && controller.Connected && !controller.Busy &&
            target.Matches(controller.Generation, controller.Sessions.FirstOrDefault(x => x.Id == row.Id));

        if (overviewActionPending || !Current()) return;
        overviewActionPending = true;
        try
        {
            if (action == OverviewAction.Show)
            {
                await show(row.Id);
                return;
            }

            if (!row.CanEnd) return;
            if (target.Matches(active.Controller.Generation, active.Controller.Current))
            {
                await endActive();
                return;
            }

            if (!await TerminalEnder.ConfirmAsync(dialogs, row.Pid)) return;
            if (!Current()) throw new InvalidOperationException(SessionErrorCodes.SessionMissing);
            // A split pane of this window may hold the lease through its own connection.
            var holder = panes.Views.Values.FirstOrDefault(view => view.Controller.Current is { CanWrite: true } own &&
                own.Id == row.Id)?.Controller ?? controller;
            var result = await TerminalEnder.EndAsync(holder, row.Id, onlyIfIdle: false,
                info => target.Matches(holder.Generation, info) && info.Epoch == target.Session.Epoch && Current());
            if (result == EndResult.Controlled) throw new InvalidOperationException(SessionErrorCodes.Observer);
            if (result == EndResult.Changed) throw new InvalidOperationException(SessionErrorCodes.StaleEpoch);
            if (result == EndResult.Gone) throw new InvalidOperationException(SessionErrorCodes.SessionMissing);
            if (result != EndResult.Ended) throw new InvalidOperationException();
            if (holder != controller) await controller.RefreshListAsync();
            if (!life.Ending) notices.Post($"Terminal ended · PID {row.Pid}", NoticeSeverity.Success);
        }
        catch (Exception error) when (error is InvalidOperationException or IOException or
            OperationCanceledException or TimeoutException or UnauthorizedAccessException or
            System.ComponentModel.Win32Exception or InvalidDataException)
        {
            if (life.Ending) return;
            notices.Post(error.Message switch
            {
                SessionErrorCodes.Observer => "Another window controls this terminal. Open it to review control.",
                SessionErrorCodes.StaleEpoch => "Control changed. Review the terminal and try again.",
                SessionErrorCodes.SessionMissing or SessionErrorCodes.SessionClosed or SessionErrorCodes.SessionExited or SessionErrorCodes.HostChanged =>
                    "This terminal is no longer available.",
                _ => action == OverviewAction.Show ? "Could not show the terminal." :
                    "Could not confirm termination. Check the terminal list."
            }, NoticeSeverity.Warning);
        }
        finally { overviewActionPending = false; }
    }

    // A terminal that a pane already shows is focused there instead of being opened a second time.
    internal async Task ShowTerminalAsync(Guid session, Func<Guid?, Task> open)
    {
        if (ExplorerNavigation.FindTerminal(windows, session) is { } node)
        {
            node.Owner.Navigator.BringForward();
            await node.Owner.Parts.Sessions.Navigation.SelectAsync(node);
            return;
        }
        await open(session);
    }
}
