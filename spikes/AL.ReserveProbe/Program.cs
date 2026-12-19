using AL.PtyProbe;

if (args is ["--load-detail"])
{
    using var deadline = new Timer(_ => Environment.Exit(3), null, 30000, Timeout.Infinite);
    if (!ControlledScript.AwaitRelease()) return 4;
    ReserveExperiment.Run(MemoryDiagnostic.CurrentVariant());
    Thread.Sleep(Timeout.Infinite);
    return 3;
}
if (args is not ["A" or "B", var shell] || !Path.IsPathFullyQualified(shell) || !File.Exists(shell))
{
    Console.Error.WriteLine("Usage: AL.ReserveProbe.exe A|B <absolute path to pwsh.exe>");
    return 2;
}

using var watchdog = new Timer(_ => Environment.Exit(124), null, 45000, Timeout.Infinite);
Environment.SetEnvironmentVariable(MemoryDiagnostic.Selector, args[0]);
return ResourceTrial.Run("memory-detail", shell);
