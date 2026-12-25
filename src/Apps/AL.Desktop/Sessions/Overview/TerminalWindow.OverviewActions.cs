using AL.Commands;
using AL.Session.Contracts;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private bool overviewActionPending;

    private async Task RunOverviewActionAsync(SessionOverviewRow row, OverviewAction action)
    {
        var target = row.Target;
        bool Current() => !closing && controller.Connected && !controller.Busy &&
            target.Matches(controller.Generation, controller.Sessions.FirstOrDefault(x => x.Id == row.Id));

        if (overviewActionPending || !Current()) return;
        overviewActionPending = true;
        try
        {
            if (action == OverviewAction.Show)
            {
                await ShowTerminalAsync(row.Id);
                return;
            }

            if (!row.CanEnd || !AllowsAction(CapabilityRegistry.EndSession)) return;
            if (target.Matches(ActiveController.Generation, ActiveController.Current))
            {
                var outcome = await RunWorkspaceActionAsync(CapabilityRegistry.EndSession, ActiveViewId);
                if (!closing) ShowCommandResult(outcome);
                return;
            }

            if (!await TerminalEnder.ConfirmAsync(this, DialogTheme, row.Pid)) return;
            if (!Current()) throw new InvalidOperationException(SessionErrorCodes.SessionMissing);
            // A split pane of this window may hold the lease through its own connection.
            var holder = panes.Values.FirstOrDefault(view => view.Controller.Current is { CanWrite: true } own &&
                own.Id == row.Id)?.Controller ?? controller;
            var result = await TerminalEnder.EndAsync(holder, row.Id, onlyIfIdle: false,
                info => target.Matches(holder.Generation, info) && info.Epoch == target.Session.Epoch && Current());
            if (result == EndResult.Controlled) throw new InvalidOperationException(SessionErrorCodes.Observer);
            if (result == EndResult.Changed) throw new InvalidOperationException(SessionErrorCodes.StaleEpoch);
            if (result == EndResult.Gone) throw new InvalidOperationException(SessionErrorCodes.SessionMissing);
            if (result != EndResult.Ended) throw new InvalidOperationException();
            if (holder != controller) await controller.RefreshListAsync();
            if (!closing) Notify($"Terminal ended · PID {row.Pid}", NoticeSeverity.Success);
        }
        catch (Exception error) when (error is InvalidOperationException or IOException or
            OperationCanceledException or TimeoutException or UnauthorizedAccessException or
            System.ComponentModel.Win32Exception or InvalidDataException)
        {
            if (closing) return;
            Notify(error.Message switch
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
    private async Task ShowTerminalAsync(Guid session)
    {
        foreach (var window in OpenSessionWindows().OrderByDescending(window => window == this))
        {
            if (window.restoringMainSnapshot) continue;
            foreach (var (screen, layout) in window.layouts.ToArray())
            {
                var leaf = layout.Panes.FirstOrDefault(pane =>
                    (window.panes.GetValueOrDefault(pane.PaneId)?.Controller.Current?.Id ?? pane.SessionId) == session);
                if (leaf is null || window.tabs.FindView(screen) is null) continue;
                if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
                window.Activate();
                await window.SelectOverviewNodeAsync(new(window, screen, leaf.PaneId, "", "", false, 0));
                return;
            }
        }
        await SelectAsync(session);
    }

    private Task<bool> ShowTerminalPreviewAsync(SessionOverviewRow row, TerminalFrame frame)
    {
        var preview = new TerminalView
        {
            Name = "OverviewPreviewFrame", ColorTheme = DialogTheme, CanWrite = false,
            IsHitTestVisible = false, Focusable = false,
            Width = frame.Columns * TerminalGrid.CellWidth + 2 * TerminalGrid.Inset,
            Height = frame.Rows * TerminalGrid.CellHeight + 2 * TerminalGrid.Inset
        };
        preview.Show(frame);
        var dismiss = ActionButton("Close");
        var open = ActionButton("Open terminal", WorkspaceButtonVariant.Primary);
        var dialog = new Window
        {
            Title = $"Preview · {row.Model.Title} · PID {row.Pid}",
            Width = Math.Min(960, Math.Max(360, preview.Width + 40)),
            Content = new StackPanel
            {
                Margin = new Thickness(18), Spacing = 12,
                Children =
                {
                    new TextBlock { Text = "Read-only snapshot", Foreground = Muted, FontSize = WorkspaceStyle.FontSize },
                    new Viewbox { Child = preview, Stretch = Stretch.Uniform,
                        MaxHeight = Math.Max(140, Bounds.Height * .65) },
                    new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 8, Children = { dismiss, open } }
                }
            }
        };
        dismiss.Click += (_, _) => CloseAlDialog(dialog);
        open.Click += (_, _) => CloseAlDialog(dialog, true);
        return ShowAlDialogAsync<bool>(dialog, () => dismiss.Focus());
    }
}
