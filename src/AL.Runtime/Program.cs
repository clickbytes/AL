using AL.Runtime.Broker;
using AL.Runtime.ConsoleApi;
using Modules;
using System.Text;
using System.Text.Json;

Console.OutputEncoding = new UTF8Encoding(false);
using var shutdown = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; shutdown.Cancel(); };
try
{
    if (args is ["diagnose", "ipc"])
    {
        if (!OperatingSystem.IsWindows()) throw new ModuleError("unsupported_platform");
        Console.WriteLine(await AL.Runtime.Diagnostics.IpcDiagnostics.RunAsync(shutdown.Token));
    }
    else if (args is ["serve" or "broker", ..])
    {
        if (!OperatingSystem.IsWindows()) throw new ModuleError("unsupported_platform");
        await BrokerCommand.RunAsync(args, shutdown.Token);
    }
    else Console.WriteLine(await Command.Execute(args, shutdown.Token));
    return 0;
}
catch (ModuleError ex) { return Reject(ex.Message, 2); }
catch (OperationCanceledException) when (shutdown.IsCancellationRequested) { return Reject("cancelled", 3); }
catch (Exception) { return Reject("runtime_failure", 1); }

static int Reject(string error, int code)
{
    Console.Error.WriteLine(JsonSerializer.Serialize(new Failure(error), ResponseJson.Default.Failure));
    return code;
}
