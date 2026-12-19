using System.Diagnostics;
using System.Text.Json;
using AL.StreamProbe;

try
{
    var config = Scenario.Parse(args[1..4]);
    using var watchdog = new Timer(_ => Environment.Exit(124), null,
        (config.Seconds + 35) * 1000, Timeout.Infinite);
    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(config.Seconds + 20));
    using var transport = new Transport();
    if (args is ["owner", _, _, _, var endpoint, var parent])
    {
        await transport.Serve(endpoint, uint.Parse(parent), config, cts.Token);
        return 0;
    }
    bool pipe = args[0] == "pipe";
    if (!pipe && args[0] != "local") return 2;
    var current = Process.GetCurrentProcess();
    var setup = Stopwatch.StartNew();
    Process? owner = null;
    try
    {
        if (pipe)
        {
            string name = "al-flow-" + Guid.NewGuid().ToString("N") + "-";
            transport.Listen(name, config.Sessions);
            owner = Process.Start(new ProcessStartInfo(Environment.ProcessPath!)
            {
                UseShellExecute = false, CreateNoWindow = true,
                ArgumentList = { "owner", args[1], args[2], args[3], name, current.Id.ToString() }
            }) ?? throw new Exception("No producer");
            await transport.Accept(owner, cts.Token);
        }
        var trial = new Trial(config, pipe ? null : new Producer(config, null), pipe ? transport : null);
        setup.Stop();
        var sample = await trial.Run(cts.Token);
        var finish = Stopwatch.StartNew();
        if (owner != null && (!owner.WaitForExit(5000) || owner.ExitCode != 0))
            throw new Exception("Unconfirmed producer exit");
        transport.Dispose();
        finish.Stop();
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            Config = config, Mode = args[0], SetupMs = setup.Elapsed.TotalMilliseconds,
            FinishMs = finish.Elapsed.TotalMilliseconds, Sample = sample,
            ClientCpuMs = current.TotalProcessorTime.TotalMilliseconds,
            OwnerCpuMs = owner?.TotalProcessorTime.TotalMilliseconds, Exit = owner?.ExitCode
        }));
        return 0;
    }
    finally
    {
        cts.Cancel();
        transport.Dispose();
        if (owner != null)
        {
            if (!owner.HasExited && !owner.WaitForExit(2500))
            {
                owner.Kill();
                if (!owner.WaitForExit(5000)) throw new TimeoutException("Producer cleanup failed");
            }
            owner.Dispose();
        }
    }
}
catch (Exception error)
{
    Console.Error.WriteLine(error);
    return 1;
}
