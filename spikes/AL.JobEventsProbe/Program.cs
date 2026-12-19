using AL.PtyProbe;
using System.Text.Json;

if (args is ["--allocate", "24" or "52"]) return ChildSession.Run(int.Parse(args[1]));
if (args is not ["384" or "320", "control" or "limit", var shell] ||
    !Path.IsPathFullyQualified(shell) || !File.Exists(shell))
{
    Console.Error.WriteLine("AL.JobEventsProbe.exe 384|320 control|limit <absolute path to pwsh.exe>");
    return 2;
}

using var watchdog = new Timer(_ => Environment.Exit(124), null, 45000, Timeout.Infinite);
var trial = new EventTrial(uint.Parse(args[0]), args[1] == "control", shell);
trial.Run();
Console.WriteLine(JsonSerializer.Serialize(trial, new JsonSerializerOptions {
    WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase
}));
// Success refers only to the complete collection and cleanup, never to GOV-03.
return trial.Completed ? 0 : 1;
