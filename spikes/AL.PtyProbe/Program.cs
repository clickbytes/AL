using System.Runtime.InteropServices;
using System.Text.Json;
using AL.PtyProbe;

if (args is ["--tui"]) return Tui.Run();
if (args is ["--descendant"]) return ControlledScript.Child();
if (args is ["--client", ..]) return SessionClient.Run(args[1..]);
if (args is ["--load-cpu" or "--load-memory" or "--load-detail" or "--load-combined"])
{
    using var deadline = new Timer(_ => Environment.Exit(3), null, args[0] == "--load-combined" ? 40000 : 30000, Timeout.Infinite);
    if (!ControlledScript.AwaitRelease()) return 4;
    if (args[0] == "--load-cpu") CpuLoad.Run();
    else if (args[0] == "--load-combined")
        CpuLoad.Run(() => MemoryLoad.AllocateAndRelease(MemoryDiagnostic.Pause));
    else
    {
        MemoryLoad.AllocateAndRelease(args[0] == "--load-detail" ? MemoryDiagnostic.Pause : null);
        Thread.Sleep(Timeout.Infinite);
    }
    return 3;
}
bool containment = args is ["--containment", _];
bool crash = args is ["--crash" or "--crash-owner", _];
bool measurement = args is ["--measure", "cpu5" or "cpu15" or "memory" or "memory-detail" or "session" or "session15" or "combined", _];
if ((!measurement && !containment && !crash && args.Length != 1) ||
    !Path.IsPathFullyQualified(args[^1]) || !File.Exists(args[^1]))
{
    Console.Error.WriteLine("Usage: AL.PtyProbe.exe [--containment | --crash | --measure cpu5|cpu15|memory|memory-detail|session|session15|combined] <absolute path to pwsh.exe>");
    return 2;
}

// Last resort for synchronous Win32 calls, including pre-24H2 ClosePseudoConsole.
using var watchdog = new Timer(_ => Environment.Exit(124), null, 45000, Timeout.Infinite);
if (containment) return Containment.Run(args[1]);
if (crash) return args[0] == "--crash" ? CrashSupervisor.Run(args[1]) : ResourceTrial.Run("owner", args[1]);
if (measurement) return ResourceTrial.Run(args[1], args[2]);
var trace = new Trace();
ConPty? shell = null, tui = null;
string? failure = null;
try
{
    const string startup = """
        -NoLogo -NoProfile -NoExit -Command "Remove-Module PSReadLine -ErrorAction SilentlyContinue; [Console]::InputEncoding=[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false); function prompt { 'AL> ' }; 'PS-READY-'+[Console]::WindowWidth+'x'+[Console]::WindowHeight"
        """;
    using (shell = new ConPty(90, 24))
    using (tui = new ConPty(80, 25))
    {
        using var ps = shell.Launch(args[0], startup);
        using var app = tui.Launch(Environment.ProcessPath!, "--tui");
        Interaction.Run(new Driver(shell, ps, "PS", trace), new Driver(tui, app, "TUI", trace));
    }
    Interaction.CheckIsolation(shell.Bytes, tui.Bytes);
}
catch (Exception error)
{
    failure = error.Message;
}
Console.WriteLine(JsonSerializer.Serialize(new
{
    status = failure == null ? "PASS" : "FAIL",
    failure,
    os = Environment.OSVersion.VersionString,
    runtime = RuntimeInformation.FrameworkDescription,
    architecture = RuntimeInformation.ProcessArchitecture.ToString(),
    pwsh = System.Diagnostics.FileVersionInfo.GetVersionInfo(args[0]).ProductVersion,
    trace.Started,
    trace.Steps,
    Shell = shell?.Bytes,
    Tui = tui?.Bytes
}, new JsonSerializerOptions { WriteIndented = true }));
return failure == null ? 0 : 1;
