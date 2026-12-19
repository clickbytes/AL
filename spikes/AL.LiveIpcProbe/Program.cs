using System.Text.Json;
using AL.LiveIpcProbe;

using var watchdog = new Timer(_ => Environment.Exit(124), null, 45000, Timeout.Infinite);
using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
try
{
#if !POLL
    if (args is ["check"]) { SignalTests.Run(); return 0; }
#endif
    if (args is ["tui"]) return ProbeTui.Run();
    if (args is ["owner", var name, var file])
    {
        Console.WriteLine(JsonSerializer.Serialize(await Owner.Run(name, file, deadline.Token)));
        return 0;
    }
    if (args is ["flow" or "resume" or "abort", var history] && File.Exists(history))
    {
        Console.WriteLine(JsonSerializer.Serialize(await Launcher.Run(args[0], history, deadline.Token)));
        return 0;
    }
    Console.Error.WriteLine("Expected flow|resume|abort and the path to the PID history");
    return 2;
}
catch (Exception error)
{
    Console.Error.WriteLine(error);
    return 1;
}
