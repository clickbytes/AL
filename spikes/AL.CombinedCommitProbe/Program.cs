using AL.PtyProbe;
using System.Text.Json;

if (args is ["--client", var key]) return SessionClient.Run([key]);
if (args is ["--allocate", "24" or "48"]) return CombinedChild.Run(int.Parse(args[1]));
if (args is not ["startup-stop" or "control" or "limit", var shell] ||
    !Path.IsPathFullyQualified(shell) || !File.Exists(shell))
{
    Console.Error.WriteLine("AL.CombinedCommitProbe.exe startup-stop|control|limit <absolute path to pwsh.exe>");
    return 2;
}

using var watchdog = new Timer(_ => Environment.Exit(124), null, 55000, Timeout.Infinite);
var trial = new CombinedTrial(args[0], shell);
trial.Run();
Console.WriteLine(JsonSerializer.Serialize(trial, new JsonSerializerOptions {
    WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase
}));
return trial.Completed ? 0 : 1;
