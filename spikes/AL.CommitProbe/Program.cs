using AL.PtyProbe;

const string SizeVariable = "AL_COMMIT_PROBE_MIB";
if (args is ["--load-detail"])
{
    using var deadline = new Timer(_ => Environment.Exit(3), null, 30000, Timeout.Infinite);
    if (!ControlledScript.AwaitRelease()) return 4;
    int size = Environment.GetEnvironmentVariable(SizeVariable) switch
    {
        "2" => 2,
        "8" => 8,
        _ => throw new InvalidDataException("Invalid retry size")
    };
    MemoryLoad.AllocateAndRelease((attempt, error) =>
    {
        MemoryDiagnostic.Pause(attempt, error);
        if (error == 1455 && attempt <= 51) MemoryLoad.Retry(size);
    });
    Thread.Sleep(Timeout.Infinite);
    return 3;
}
if (args is not ["2" or "8", var shell] || !Path.IsPathFullyQualified(shell) || !File.Exists(shell))
{
    Console.Error.WriteLine("Usage: AL.CommitProbe.exe 2|8 <absolute path to pwsh.exe>");
    return 2;
}
using var watchdog = new Timer(_ => Environment.Exit(124), null, 45000, Timeout.Infinite);
Environment.SetEnvironmentVariable(SizeVariable, args[0]);
return ResourceTrial.Run("memory-detail", shell);
