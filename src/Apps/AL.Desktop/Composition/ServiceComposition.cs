using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;

namespace AL.Desktop;

/// <summary>Runs the services of the process together with its interface.</summary>
internal static class ServiceComposition
{
    // Shorter than the patience of SingleInstance: a new start waits for this process to end.
    private static readonly TimeSpan EndLimit = TimeSpan.FromSeconds(8);

    /// <summary>Starts the services now. The handler ends them when the interface exits, before the process.</summary>
    internal static EventHandler<ControlledApplicationLifetimeExitEventArgs> Run(AppServices services)
    {
        var host = Start(services);
        // Exit is raised while the dispatcher still runs: the ends need it, and nothing may wait for it afterwards.
        return (_, _) => Finish(host.DisposeAsync().AsTask());
    }

    /// <summary>Starts the services. Whoever has no lifetime to end them with disposes the host.</summary>
    internal static ServiceHost Start(AppServices services)
    {
        var host = new ServiceHost(services.Steps(), Report);
        _ = UiCommand.RunAsync(host.StartAsync, "Start services");
        return host;
    }

    /// <summary>Keeps the dispatcher running until the task is done, for a limited time.</summary>
    private static void Finish(Task end)
    {
        if (!end.IsCompleted)
        {
            // Not disposed: the continuation can come after the limit.
            var done = new CancellationTokenSource(EndLimit);
            _ = end.ContinueWith(_ => done.Cancel(), TaskScheduler.Default);
            Dispatcher.UIThread.MainLoop(done.Token);
        }
        if (!end.IsCompleted) Report("End services", new TimeoutException("The services did not end in time."));
        else if (end.Exception is { } failure) Report("End services", failure);
    }

    private static void Report(string doing, Exception failure) => UiFailureReporter.ReportUnhandled(failure, doing);
}
