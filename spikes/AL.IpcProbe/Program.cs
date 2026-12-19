using System.Diagnostics;
using System.IO.Pipes;
using System.Text.Json;
using AL.IpcProbe;

if (args.Length != 3 || args[0] is not ("local" or "pipe" or "worker"))
{
    Console.Error.WriteLine("AL.IpcProbe local|pipe capture.json trial");
    return 2;
}

// Independent of the pool and async cancellation, including if the parent disappears.
new Thread(() => { Thread.Sleep(30_000); Environment.Exit(124); }) { IsBackground = true }.Start();
using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
var ct = deadline.Token;
try
{
    using var capture = JsonDocument.Parse(File.ReadAllBytes(args[1]));
    byte[] seed = capture.RootElement.GetProperty("Tui").GetBytesFromBase64();
    if (seed.Length != 888) throw new InvalidDataException("expected IT-0003 TUI recording 01");
    if (args[0] == "worker")
    {
        await Worker.Run(args[2], seed, ct);
        return 0;
    }
    await Frames.CheckFailures();
    var run = args[0] == "local"
        ? new Run(await new Experiment(new LocalPeer(new DataSource(seed)), seed).Run(ct), null, 0, null)
        : await PipeRun.Measure(args[1], seed, ct);
    Console.WriteLine(JsonSerializer.Serialize(new
    {
        Mode = args[0], Trial = args[2], Run = run,
        OversizeRejected = true, TruncationRejected = true, ExcessRejected = true,
        PendingWriteCanceled = true, Errors = 0
    }));
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine(error);
    return 1;
}
