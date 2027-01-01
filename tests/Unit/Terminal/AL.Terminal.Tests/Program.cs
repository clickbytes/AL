using System.Diagnostics;
using AL.Session.Contracts;
using AL.Terminal;

if (File.Exists("extension-terminal-fixture-mode") || args.FirstOrDefault() == "--al-terminal-session")
{
    Check(args is ["--al-terminal-session", "fixture.terminal"] && File.Exists("extension-terminal-fixture-mode"),
        "external terminal launch argv and working directory");
    Console.WriteLine("EXT-TERMINAL-FIXTURE-READY");
    while (Console.ReadLine() is { } line)
        Console.WriteLine($"EXT-TERMINAL-ACK {line}");
    return;
}

if (args is ["extension-pressure", var fixture])
{
    await ExtensionPressureChecks.RunAsync(fixture);
    return;
}

if (args is ["stop-folder"])
{
    await StopFolderChecks.RunAsync(CancellationToken.None);
    return;
}
if (args is ["retention"])
{
    RetentionChecks.Run();
    return;
}

if (args is ["prompts"])
{
    PromptChecks.Run();
    await RealPromptChecks.RunAsync();
    await WrappedPromptChecks.RunAsync();
    return;
}

if (args is ["history-probe"])
{
    HistoryChecks.Run();
    HistoryChecks.Measure();
    return;
}
if (args is ["history-capacity"])
{
    HistoryChecks.Run();
    HistoryChecks.MeasureCapacity();
    return;
}

if (args is [ProcessTreeChecks.Parent])
{
    await ProcessTreeChecks.RunParentAsync();
    return;
}
if (args is [ProcessTreeChecks.Leaf])
{
    await ProcessTreeChecks.RunLeafAsync();
    return;
}

if (args is ["owner"])
{
    await using var terminal = await TerminalSession.StartAsync("powershell", 90, 24, default);
    int childId = await StartChildAsync(terminal, default);
    Console.WriteLine($"{terminal.ProcessId} {childId}");
    await Task.Delay(TimeSpan.FromSeconds(30));
    return;
}

CheckFragmentedTerminal();
HistoryChecks.Run();
ColorRoleChecks.Run();
CursorBellChecks.Run();
await SignalChecks.RunAsync();
CheckShellCatalog();
ShellCatalogChecks.Run();
await RealShellChecks.RunAsync();
await IdleShellChecks.RunAsync();
PromptChecks.Run();
await RealPromptChecks.RunAsync();
await WrappedPromptChecks.RunAsync();
// The checks of installed shells before this have limits of their own. So has each group from here on, so that a slow
// group does not use up the time of the next one.
var groupLimit = TimeSpan.FromSeconds(30);
foreach (var check in (Func<CancellationToken, Task>[])
    [GenericCliChecks.RunAsync, LaunchContextChecks.RunAsync, ProcessTreeChecks.RunAsync, StopFolderChecks.RunAsync,
        CheckExtensionTerminalAsync, CheckBlockedInputCancellationAsync])
{
    using var limit = new CancellationTokenSource(groupLimit);
    await check(limit.Token);
}
// Each group below starts the time again. The PowerShell shells of these groups start in a temporary profile.
var profile = TemporaryProfile.Enter();
using var timeout = new CancellationTokenSource(groupLimit);
await using (var powershell = await TerminalSession.StartAsync("powershell", 90, 24, timeout.Token))
await using (var cmd = await TerminalSession.StartAsync("cmd", 90, 24, timeout.Token))
{
    using var psProcess = Process.GetProcessById(powershell.ProcessId);
    using var cmdProcess = Process.GetProcessById(cmd.ProcessId);
    Check(powershell.ProcessId != cmd.ProcessId && powershell.StartedUtcTicks == psProcess.StartTime.ToUniversalTime().Ticks,
        "distinct live identities");
    await powershell.WriteAsync("'AL-'+'POWERSHELL-READY'\r", timeout.Token);
    await cmd.WriteAsync("echo AL-CMD-READY\r", timeout.Token);
    var ps = await WaitFor(powershell, f => Contains(f, "AL-POWERSHELL-READY"));
    var first = await WaitFor(cmd, f => Contains(f, "AL-CMD-READY"));
    Check(!Contains(first, "AL-POWERSHELL-READY") && !Contains(ps, "AL-CMD-READY"), "stream isolation");

    // Like PowerShell -> npm/Node -> native CLI, without depending on installed global packages.
    await powershell.WriteAsync("$env:AL_NESTED='NESTED'; cmd.exe /d /c 'cmd.exe /d /c echo AL-%AL_NESTED%-READY'\r", timeout.Token);
    await WaitFor(powershell, frame => Contains(frame, "AL-NESTED-READY"));
    Console.WriteLine("PASS PowerShell launches a wrapper and its native child in one job");

    timeout.CancelAfter(groupLimit);
    ITerminalSession measured = cmd;
    var beforeUsage = measured.ReadResources();
    Check(ProcessTreeChecks.Unlimited(beforeUsage) && ProcessTreeChecks.Unlimited(powershell.ReadResources()),
        "ordinary shells start without limits");
    Check(beforeUsage.AncestorCpuBasisPoints.State == ResourceReadingState.Unknown &&
        beforeUsage.AncestorMemoryBytes.State == ResourceReadingState.Unknown &&
        beforeUsage.AncestorProcesses.State == ResourceReadingState.Unknown, "ancestor limits remain unknown");
    Check(beforeUsage.TotalCpuTime100ns is { State: ResourceReadingState.Known, Value: >= 0 } &&
        beforeUsage.CurrentJobCommitBytes is { State: ResourceReadingState.Known, Value: > 0 } &&
        beforeUsage.PeakJobMemoryBytes is { State: ResourceReadingState.Known, Value: > 0 } &&
        beforeUsage.ActiveProcesses is { State: ResourceReadingState.Known, Value: 1 }, "live job accounting");
    var commitScript = """
        $size = 32MB
        $buffer = [Runtime.InteropServices.Marshal]::AllocHGlobal($size)
        for ($offset = 0; $offset -lt $size; $offset += 4096) {
            [Runtime.InteropServices.Marshal]::WriteByte($buffer, $offset, 1)
        }
        Write-Output AL-COMMIT-ALLOCATED
        Start-Sleep -Seconds 4
        [Runtime.InteropServices.Marshal]::FreeHGlobal($buffer)
        """;
    var encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(commitScript));
    await cmd.WriteAsync($"powershell.exe -NoProfile -EncodedCommand {encoded} & echo AL-COMMIT-CHILD-ENDED\r", timeout.Token);
    await WaitFor(cmd, frame => Lines(frame).Any(line => line.Trim() == "AL-COMMIT-ALLOCATED"));
    var allocatedCommit = measured.ReadResources().CurrentJobCommitBytes.Value;
    await WaitFor(cmd, frame => Lines(frame).Any(line => line.Trim() == "AL-COMMIT-CHILD-ENDED"));
    var restoredCommit = measured.ReadResources().CurrentJobCommitBytes.Value;
    Check(allocatedCommit > beforeUsage.CurrentJobCommitBytes.Value + 16 * 1024 * 1024 &&
        restoredCommit < allocatedCommit, "job commit rises with child allocation and falls after the child exits");
    Console.WriteLine($"PASS live job commit {beforeUsage.CurrentJobCommitBytes.Value}->{allocatedCommit}->{restoredCommit} bytes");
    Check(!SetCpu(measured, 0) && !SetCpu(measured, 4001) && ProcessTreeChecks.Unlimited(measured.ReadResources()),
        "invalid CPU limits rejected");
    // The job of this shell has never had a limit.
    Check(measured.TrySetLimits(TerminalJobLimits.None) && ProcessTreeChecks.Unlimited(measured.ReadResources()),
        "no limit can be set on a job without limits");
    Check(measured.TrySetLimits(TerminalJobLimits.None with { Processes = 32 }) && measured.ReadResources() is
        {
            LocalProcesses.Value: 32, LocalCpuBasisPoints.State: ResourceReadingState.Unconfigured,
            LocalMemoryBytes.State: ResourceReadingState.Unconfigured
        }, "one limit can be set alone");
    Check(measured.TrySetLimits(TerminalJobLimits.Economical), "limit a running job");
    var limited = measured.ReadResources();
    Check(limited.RequestedLimits == TerminalJobLimits.Economical &&
        limited.LocalCpuBasisPoints is { State: ResourceReadingState.Known, Value: 500 } &&
        limited.LocalMemoryBytes is { State: ResourceReadingState.Known, Value: 1073741824 } &&
        limited.LocalProcesses is { State: ResourceReadingState.Known, Value: 16 }, "requests and local job limits");
    Check(SetCpu(measured, 350), "lower live CMD CPU limit");
    var throttled = measured.ReadResources();
    Check(throttled.RequestedCpuBasisPoints.Value == 350 && throttled.LocalCpuBasisPoints.Value == 350 &&
        ProcessTreeChecks.Unlimited(powershell.ReadResources()) &&
        throttled.LocalMemoryBytes == limited.LocalMemoryBytes && throttled.LocalProcesses == limited.LocalProcesses,
        "live update affects only target CPU limit");
    Check(measured.TrySetLimits(TerminalJobLimits.None) && ProcessTreeChecks.Unlimited(measured.ReadResources()),
        "every limit of a running job can be removed");
    Check(measured.TrySetLimits(TerminalJobLimits.Economical with { CpuBasisPoints = 350 }) &&
        measured.ReadResources().LocalMemoryBytes == limited.LocalMemoryBytes &&
        measured.ReadResources().LocalProcesses == limited.LocalProcesses, "removed limits can be set again");

    timeout.CancelAfter(TimeSpan.FromSeconds(75));
    cmd.Resize(100, 30);
    var resized = cmd.Snapshot(first.Offset);
    Check(resized is { Columns: 100, Rows: 30, Gap: false } && resized.Offset > first.Offset, "resize");
    await cmd.WriteAsync("for /L %i in (1,1,1700) do @echo AL-FILL-0123456789012345678901234567890123456789-%i\r", timeout.Token);
    var advanced = await WaitFor(cmd, f => Contains(f, "AL-FILL-0123456789012345678901234567890123456789-1700"), first.Offset,
        // The shell writes these lines with the lowered CPU limit, so a busy machine needs longer.
        seconds: 45);
    Check(advanced.Gap && advanced.History.Length == 100 && advanced.CursorRow < advanced.Rows,
        "gap, history and cursor");
    Check(!cmd.Snapshot(advanced.Offset).Gap && !cmd.Snapshot(-1).Gap, "fresh cursors");
    var afterUsage = measured.ReadResources();
    Check(afterUsage.TotalCpuTime100ns.Value > beforeUsage.TotalCpuTime100ns.Value &&
        afterUsage.PeakJobMemoryBytes.Value >= beforeUsage.PeakJobMemoryBytes.Value &&
        SetCpu(measured, 1500) && measured.ReadResources().LocalCpuBasisPoints.Value == 1500 &&
        SetCpu(measured, 500) && measured.ReadResources().LocalCpuBasisPoints.Value == 500,
        "job counters grow with output and original limit can be restored");
    Console.WriteLine($"PASS job resource query and live CPU limit 500→350→1500→500; CPU time {beforeUsage.TotalCpuTime100ns.Value}->{afterUsage.TotalCpuTime100ns.Value} (100 ns), peak {afterUsage.PeakJobMemoryBytes.Value} bytes");
    Console.WriteLine($"PASS isolated shells and resize {first.Offset}->{resized.Offset}, history {advanced.History.Length}, gap at {advanced.Offset}");

    timeout.CancelAfter(groupLimit);
    await powershell.WriteAsync("function prompt { 'AL-TEST> ' }\r", timeout.Token);
    await WaitFor(powershell, f => Lines(f).Any(line => line.TrimEnd() == "AL-TEST>"));
    await powershell.WriteAsync("'AL-'+'INTERRUPT-READY'; while ($true) { Start-Sleep -Seconds 1 }\r", timeout.Token);
    var beforeInterrupt = await WaitFor(powershell, f => Contains(f, "AL-INTERRUPT-READY"));
    await powershell.WriteAsync("\u0003", timeout.Token);
    await WaitFor(powershell, f => f.Offset > beforeInterrupt.Offset &&
        Lines(f).Length > f.CursorRow && Lines(f)[f.CursorRow].TrimEnd() == "AL-TEST>");
    await powershell.WriteAsync("'AL-'+'INTERRUPTED'\r", timeout.Token);
    await WaitFor(powershell, f => Contains(f, "AL-INTERRUPTED"));
    Console.WriteLine("PASS Ctrl+C interrupts the loop and the shell accepts fresh input");

    await cmd.DisposeAsync();
    await cmdProcess.WaitForExitAsync(timeout.Token);
    Check(cmd.HasExited && !powershell.HasExited && !cmd.DrainFailed && !powershell.DrainFailed, "explicit disposal");
    Check(!SetCpu(measured, 350) && measured.ReadResources().ActiveProcesses.State == ResourceReadingState.Unknown,
        "disposed job does not return stale accounting or accept CPU changes");
    Console.WriteLine("PASS disposing CMD ends its process while PowerShell stays alive");
}

timeout.CancelAfter(groupLimit);
await using (var terminal = await TerminalSession.StartAsync("powershell", 90, 24, timeout.Token))
{
    using var root = Process.GetProcessById(terminal.ProcessId);
    using var child = Process.GetProcessById(await StartChildAsync(terminal, timeout.Token));
    _ = root.Handle;
    _ = child.Handle;
    Check(!root.HasExited && !child.HasExited, "shell and child are running before stop");
    await terminal.StopProgramsAsync().WaitAsync(timeout.Token);
    Check(root.HasExited && child.HasExited && terminal.LastFrame is null,
        "stop confirms both exits before console disposal");
    Console.WriteLine("PASS stopping the terminal job ends the live shell and child before disposal");
}

timeout.CancelAfter(groupLimit);
var ownerStart = new ProcessStartInfo(Environment.ProcessPath!, "owner")
{
    RedirectStandardOutput = true,
    UseShellExecute = false
};
using var owner = Process.Start(ownerStart) ?? throw new InvalidOperationException("owner start");
try
{
    var report = await owner.StandardOutput.ReadLineAsync(timeout.Token) ??
        throw new InvalidDataException("Owner exited without reporting a process tree.");
    var ids = report.Split(' ').Select(int.Parse).ToArray();
    using var root = Process.GetProcessById(ids[0]);
    using var child = Process.GetProcessById(ids[1]);
    // Open stable OS handles before killing the owner.
    _ = root.Handle;
    _ = child.Handle;
    owner.Kill();
    await owner.WaitForExitAsync(timeout.Token);
    await root.WaitForExitAsync(timeout.Token);
    await child.WaitForExitAsync(timeout.Token);
    Console.WriteLine("PASS owner crash ends the confirmed live shell and its descendant");
}
finally
{
    if (!owner.HasExited)
        owner.Kill();
}
profile.Leave("$env:AL_NESTED=");

static async Task<int> StartChildAsync(TerminalSession terminal, CancellationToken ct)
{
    await terminal.WriteAsync(
        "$p=Start-Process -FilePath $env:ComSpec -ArgumentList '/d','/q','/k' -PassThru; 'AL-CHILD:'+$p.Id\r", ct);
    int childId = 0;
    await WaitFor(terminal, frame => Lines(frame).Any(line =>
    {
        var trimmed = line.Trim();
        return trimmed.StartsWith("AL-CHILD:", StringComparison.Ordinal) &&
            int.TryParse(trimmed["AL-CHILD:".Length..], out childId);
    }));
    return childId;
}

static void CheckShellCatalog()
{
    var provider = new WindowsTerminalProvider();
    var available = provider.Available();
    var plain = available.Where(name => KnownShells.Find(name) is not null).ToArray();
    Check(plain.Length > 0 && available.Take(plain.Length).SequenceEqual(
        KnownShells.BuiltIn.Select(shell => shell.Id).Where(plain.Contains)),
        "host advertises installed shells in default preference order");
    Check(KnownShells.BuiltIn.All(shell => provider.Supports(shell.Id)) && !provider.Supports("powershell.exe") &&
        !provider.Supports(@"C:\Windows\System32\cmd.exe"), "exact shell allowlist");
    Console.WriteLine($"PASS shell preferences ({string.Join(", ", available)}) and explicit allowlist");
}

static string[] Lines(TerminalFrame frame) =>
    frame.Runs.GroupBy(run => run.Row).Select(row => string.Concat(row.Select(run => run.Text))).ToArray();

static bool Contains(TerminalFrame frame, string token) =>
    Lines(frame).Any(line => line.Contains(token, StringComparison.Ordinal));

// The limit only ends a check that hangs. A busy computer can hold up the start of a process for many seconds.
static async Task<TerminalFrame> WaitFor(ITerminalSession terminal, Func<TerminalFrame, bool> condition, long after = -1,
    int seconds = 60)
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
    TerminalFrame frame;
    try
    {
        do
        {
            frame = terminal.Snapshot(after);
            if (condition(frame))
                return frame;
            await Task.Delay(20, timeout.Token);
        }
        while (!terminal.HasExited);
    }
    catch (OperationCanceledException)
    {
        throw new TimeoutException($"Shell output did not arrive. {string.Join(" | ", Lines(terminal.Snapshot(after)).Where(line => !string.IsNullOrWhiteSpace(line)))}");
    }
    throw new InvalidOperationException("Shell exited.");
}

static bool SetCpu(ITerminalSession terminal, int basisPoints) =>
    terminal.TrySetLimits(terminal.ReadResources().RequestedLimits with { CpuBasisPoints = basisPoints });

static void Check(bool success, string scenario)
{
    if (!success)
        throw new InvalidOperationException(scenario);
}

static async Task CheckExtensionTerminalAsync(CancellationToken ct)
{
    IExtensionTerminalProvider provider = new WindowsExtensionTerminalProvider();
    var workspace = TestFolder.Create("al-extension-terminal-");
    {
        File.WriteAllText(Path.Combine(workspace.FullName, "extension-terminal-fixture-mode"), "");
        var executable = Environment.ProcessPath!;
        const long memory = 128L << 20;
        await RejectAsync("fixture.terminal extra", 275, memory, 1);
        await RejectAsync("fixture.terminal", 501, memory, 1);
        await RejectAsync("fixture.terminal", 275, 0, 1);
        await RejectAsync("fixture.terminal", 275, (64L << 20) - 1, 1);
        await RejectAsync("fixture.terminal", 275, memory, 3);
        await RejectAsync("fixture.terminal", 275, (384L << 20) + 1, 1);

        await using var terminal = await provider.StartExtensionSessionAsync(executable, "fixture.terminal", workspace.FullName,
            275, memory, 1, 100, 24, ct);
        using var process = Process.GetProcessById(terminal.ProcessId);
        var first = await WaitFor(terminal, frame => Contains(frame, "EXT-TERMINAL-FIXTURE-READY"));
        var resources = terminal.ReadResources();
        Check(resources.RequestedCpuBasisPoints.Value == 275 && resources.LocalCpuBasisPoints.Value == 275 &&
            resources.RequestedMemoryBytes.Value == (ulong)memory && resources.LocalMemoryBytes.Value == (ulong)memory &&
            resources.RequestedProcesses.Value == 1 && resources.LocalProcesses.Value == 1 && resources.ActiveProcesses.Value == 1,
            "external terminal requested and real job limits");
        Check(!SetCpu(terminal, 276) && SetCpu(terminal, 200) && !SetCpu(terminal, 500) &&
            terminal.ReadResources().LocalCpuBasisPoints.Value == 200 && SetCpu(terminal, 275),
            "external terminal live CPU ceiling cannot exceed the original grant");
        Check(terminal.ReadResources() is { Origin: LimitOrigin.Extension } read &&
            read.Ceiling == new TerminalJobLimits(275, (ulong)memory, 1), "external terminal ceiling is its grant");
        terminal.Resize(91, 27);
        var resized = terminal.Snapshot(first.Offset);
        Check(resized is { Columns: 91, Rows: 27 }, "external terminal resize");
        await terminal.WriteAsync("extension-live-input\r", ct);
        await WaitFor(terminal, frame => Contains(frame, "EXT-TERMINAL-ACK extension-live-input"));
        await terminal.DisposeAsync();
        await process.WaitForExitAsync(ct);
        Console.WriteLine("PASS external terminal fixed argv, ConPTY input/resize, manifest caps and teardown");

        async Task RejectAsync(string capability, int cpu, long bytes, int processes)
        {
            try
            {
                await using var invalid = await provider.StartExtensionSessionAsync(executable, capability, workspace.FullName,
                    cpu, bytes, processes, 100, 24, ct);
            }
            catch (ArgumentException) { return; }
            throw new InvalidOperationException("Invalid external terminal declaration was accepted.");
        }
    }
    workspace.Remove();
}

static async Task CheckBlockedInputCancellationAsync(CancellationToken ct)
{
    var pipe = ConsoleInputPipe.Open();
    using var reader = pipe.Reader;
    await using var writer = pipe.Writer;
    using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
    var write = writer.WriteAsync(new byte[1024 * 1024].AsMemory(), stop.Token).AsTask();
    await Task.Delay(100, ct);
    Check(!write.IsCompleted, "input pipe write must be pending without a consumer");
    stop.Cancel();
    try
    {
        await write.WaitAsync(TimeSpan.FromSeconds(5), ct);
        throw new InvalidOperationException("Pending pipe write completed instead of cancelling.");
    }
    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
    {
        Check(write.IsCanceled && writer.IsConnected && reader.IsConnected,
            "cancelling the pending write keeps the isolated pipe open");
    }
    Console.WriteLine("PASS pending async input cancels without closing either endpoint");
}

static void CheckFragmentedTerminal()
{
    using var screen = new TerminalScreen(30, 5);
    using var client = new TerminalScreen(30, 5);
    var fixture = "HISTORY\r\n\r\n\r\n\r\n\r\n\e[38;2;17;34;51mż界\e[0m\e[?1h\e[?2004h"u8;
    foreach (byte value in fixture)
    {
        screen.Feed([value]);
        client.Feed([value]);
    }
    var main = screen.Snapshot(-1);
    Check(main is { ApplicationCursor: true, BracketedPaste: true, Alternate: false } &&
        main.History.Contains("HISTORY") &&
        main.Runs.Any(run => run is { Text: "ż", Foreground: 0x112233 }) &&
        main.Runs.Any(run => run is { Text: "界", Foreground: 0x112233, CellWidths: [2] }),
        "fragmented UTF-8/VT and main history");
    foreach (byte value in "\e[?1049h\e[H\e[?25lALTERNATE"u8)
        screen.Feed([value]);
    screen.Resize(32, 6);
    var alt = screen.Snapshot(main.Offset);
    Check(alt is { Alternate: true, CursorVisible: false, Gap: false } &&
        Contains(alt, "ALTERNATE") && alt.History.SequenceEqual(main.History), "alternate buffer preserves history");
    Check(alt.Changes is { Length: > 1 }, "retained VT and resize changes");
    foreach (var change in alt.Changes!)
    {
        if (change.Bytes.Length != 0)
            client.Feed(change.Bytes);
        else
            client.Resize(change.Columns, change.Rows);
        Check(client.Offset == change.Offset, "continuous change offsets");
    }
    var replay = client.Snapshot(-1);
    Check(replay.Offset == alt.Offset && replay.Columns == alt.Columns && replay.Rows == alt.Rows &&
        replay.Alternate == alt.Alternate && replay.CursorVisible == alt.CursorVisible &&
        replay.CursorColumn == alt.CursorColumn && replay.CursorRow == alt.CursorRow &&
        Lines(replay).SequenceEqual(Lines(alt)) && replay.History.SequenceEqual(alt.History), "short reconnect replay");
    foreach (byte value in "\e[?1049l\e[?25h"u8)
        screen.Feed([value]);
    var restored = screen.Snapshot(alt.Offset);
    Check(restored is { Alternate: false, CursorVisible: true } &&
        Contains(restored, "ż界"), "restored main grid");
    screen.Feed("BATCH"u8);
    Check(screen.Snapshot(screen.Offset - 1) is { Gap: true, Changes: [] }, "non-boundary offset");
    for (int i = 0; i <= TerminalScreen.ChangeLimit; i++)
        screen.Feed([0]);
    Check(screen.Snapshot(main.Offset) is { Gap: true, Changes: [] } &&
        screen.Snapshot(screen.Offset - TerminalScreen.ChangeLimit) is
            { Gap: false, Changes.Length: TerminalScreen.ChangeLimit }, "entry limit");
    Console.WriteLine("PASS fragmented VT, UTF-8, RGB, wide cells, modes, history, short replay and change-entry limit");
}
