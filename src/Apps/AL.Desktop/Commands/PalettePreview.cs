using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed class PalettePreview(
    IActivePane active, IWindowLife life, INavigator navigator, AgentPaneTitle titles,
    INotices notices, Func<SessionOverviewRow, TerminalFrame, Task<bool>> show)
{
    internal async Task ShowAsync(OverviewTarget target, Func<bool> current)
    {
        bool StillSelected() => current() && target.Matches(active.Controller.Generation, active.Controller.Current);
        if (!StillSelected()) return;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try
        {
            var frame = await target.SnapshotAsync(timeout.Token);
            if (!StillSelected()) return;
            var title = titles.For(target.Session.Id, target.Session.Shell);
            var row = new SessionOverviewRow(target, new(title, null, null, null, "Read-only"), true, false);
            if (await show(row, frame) && StillSelected())
                navigator.RestoreFocus();
        }
        catch (Exception error) when (error is InvalidOperationException or IOException or
            OperationCanceledException or TimeoutException or UnauthorizedAccessException or
            System.ComponentModel.Win32Exception or InvalidDataException)
        {
            if (!life.Ending) notices.Post("Terminal preview unavailable.", NoticeSeverity.Warning);
        }
    }
}
