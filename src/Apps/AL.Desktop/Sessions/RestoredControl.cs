namespace AL.Desktop;

// Attachments start read-only. Only one copy of each live terminal asks the host for input.
internal static class RestoredControl
{
    internal static Task ClaimAsync(IEnumerable<(SessionController Controller, bool Active)> panes)
    {
        var candidates = panes.OrderByDescending(pane => pane.Active)
            .Select(pane => pane.Controller)
            .Where(controller => controller.Connected && controller.Current is { Exited: false })
            .DistinctBy(controller => (controller.Generation, controller.Current!.Id))
            .ToArray();
        return Task.WhenAll(candidates.Select(ClaimAsync));
    }

    private static async Task ClaimAsync(SessionController controller)
    {
        if (controller.Current is not { CanWrite: false, Exited: false } attached) return;
        var activation = controller.Activation;
        await controller.ClaimIfFreeAsync();
        if (controller.Activation == activation && controller.Current is { CanWrite: false, Exited: false })
            WatchRelease(controller, activation, attached.Epoch);
    }

    // A dying window's pipe can close just after the claim. Watch the first lease change
    // briefly, without holding up other panes or following a later manual handoff.
    internal static void WatchRelease(SessionController controller, long activation, long epoch)
    {
        var timeout = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        timeout.Tick += (_, _) => Stop();
        controller.Changed += Changed;
        timeout.Start();
        Changed();

        void Stop()
        {
            timeout.Stop();
            controller.Changed -= Changed;
        }

        void Changed()
        {
            if (controller.Activation != activation || !controller.Connected ||
                controller.Current is not { Exited: false, CanWrite: false } session)
            {
                Stop();
                return;
            }
            if (controller.Busy || session.Epoch == epoch) return;
            Stop();
            if (session.Epoch == epoch + 1) _ = controller.ClaimIfFreeAsync();
        }
    }
}
