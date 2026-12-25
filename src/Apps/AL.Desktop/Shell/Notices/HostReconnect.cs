namespace AL.Desktop;

/// <summary>The reconnection that the person asks for with the status bar or the palette.</summary>
internal sealed class HostReconnect(SessionController controller, NoticeLog notices, Action changed)
{
    private bool running;

    internal bool Running => running;

    // A first connection is not a loss. The one that the person asked for still is.
    internal bool Offline => !controller.Connected && (!controller.Busy || running);

    internal async Task RunAsync()
    {
        if (running || controller.Connected || controller.Busy) return;
        running = true;
        try
        {
            await controller.StartAsync();
            if (!controller.Connected) return;
            // The failure that offered the reconnection is over, so the success can take its place.
            if (controller.ConnectionFailure is { } lost) notices.Dismiss(lost);
            notices.Post("Reconnected to the session host", NoticeSeverity.Success);
        }
        finally
        {
            running = false;
            changed();
        }
    }
}
