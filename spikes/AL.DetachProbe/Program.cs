using AL.PtyProbe;
using System.Text;

Console.OutputEncoding = new UTF8Encoding(false);
if (args.Length == 0) return 2;
using var watchdog = new Timer(_ => Environment.Exit(124), null,
    args[0] switch { "client" => 15000, "pilot" => 90000, _ => 1910000 }, Timeout.Infinite);
try
{
    if (args is ["client", var name, var owner])
    {
        using var timeout = new CancellationTokenSource(12000);
        return await Visitor.Run(name, int.Parse(owner), timeout.Token);
    }
    if (args is ["worker"]) return Worker.Run();
    if (args is ["check"]) { Replay.Check(); return 0; }
    if (args is ["replay", var folder]) { Replay.Verify(folder); return 0; }
    if (args is ["pilot" or "long", var pwsh] && Path.IsPathFullyQualified(pwsh) && File.Exists(pwsh))
    {
        await Owner.Run(pwsh, args[0]=="pilot");
        return 0;
    }
    return 2;
}
catch (Exception error)
{
    Schedule.Record("failure", new { Name = error.GetType().Name, error.Message, Site = error.TargetSite?.Name });
    return 1;
}
