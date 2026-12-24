using System.Reflection;
using System.Threading.Channels;
using AL.FailureLog;

namespace AL.SessionHost;

/// <summary>
/// Writes the failures of the host to its failure log. A report can come from under the gate of a session, so it only
/// queues the failure and one writer goes to the disk. A failure that ends the process is written at once.
/// </summary>
internal sealed class HostFailureLog : IDisposable
{
    /// <summary>The failures that can wait for the disk. Further ones are dropped.</summary>
    internal const int Waiting = 64;
    private static readonly TimeSpan DrainLimit = TimeSpan.FromSeconds(2);
    private readonly FailureLogFile file;
    private readonly Channel<(string Operation, Exception Failure)> waiting = Channel.CreateBounded<(string, Exception)>(
        new BoundedChannelOptions(Waiting) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });
    private readonly Task writing;

    private HostFailureLog(FailureLogFile file)
    {
        this.file = file;
        writing = Task.Run(WriteWaitingAsync);
        HostFailures.Reported += Queue;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandled;
        TaskScheduler.UnobservedTaskException += OnUnobserved;
    }

    internal static FailureLogFile OpenDefault() => new(
        Path.Combine(FailureLogLocation.Folder(), FailureLogLocation.SessionHost), Build());

    /// <summary>Runs the host and records what it reports, and also the failure that ends it.</summary>
    internal static async Task<int> RunAsync(FailureLogFile file, Func<Task<int>> host)
    {
        using var log = new HostFailureLog(file);
        try { return await host(); }
        catch (Exception failure)
        {
            log.WriteLast("host.main", failure);
            throw;
        }
    }

    public void Dispose()
    {
        HostFailures.Reported -= Queue;
        AppDomain.CurrentDomain.UnhandledException -= OnUnhandled;
        TaskScheduler.UnobservedTaskException -= OnUnobserved;
        Drain();
    }

    private void Queue(string operation, Exception failure) => waiting.Writer.TryWrite((operation, failure));

    private async Task WriteWaitingAsync()
    {
        await foreach (var (operation, failure) in waiting.Reader.ReadAllAsync())
            file.Write(operation, failure);
    }

    private void Drain()
    {
        waiting.Writer.TryComplete();
        writing.Wait(DrainLimit);
    }

    // The process ends after this, so what still waits goes first.
    private void WriteLast(string operation, Exception failure)
    {
        Drain();
        file.Write(operation, failure);
    }

    private void OnUnhandled(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception failure) WriteLast("host.unhandled", failure);
    }

    private void OnUnobserved(object? sender, UnobservedTaskExceptionEventArgs e) => Queue("host.unobserved", e.Exception);

    private static string Build()
    {
        var assembly = typeof(HostFailureLog).Assembly;
        return assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString() ?? "unknown";
    }
}
