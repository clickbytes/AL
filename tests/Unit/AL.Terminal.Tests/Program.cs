using System.Diagnostics;
using AL.Session.Contracts;
using AL.Terminal;

if (args is ["retention"])
{
    RetentionChecks.Run();
    return;
}

if (args is ["owner"])
{
    await using var terminal = await TerminalSession.StartAsync("powershell", 90, 24, default);
    await terminal.WriteAsync(
        "$p=Start-Process -FilePath $env:ComSpec -ArgumentList '/d','/q','/k' -PassThru; 'AL-CHILD:'+$p.Id\r",
        default);
    int childId = 0;
    await WaitFor(terminal, frame =>
    {
        foreach (var line in Lines(frame))
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("AL-CHILD:", StringComparison.Ordinal) &&
                int.TryParse(trimmed["AL-CHILD:".Length..], out childId))
                return true;
        }
        return false;
    });
    Console.WriteLine($"{terminal.ProcessId} {childId}");
    await Task.Delay(TimeSpan.FromSeconds(30));
    return;
}

using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
CheckFragmentedTerminal();
await CheckBlockedInputCancellationAsync(timeout.Token);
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

    cmd.Resize(100, 30);
    var resized = cmd.Snapshot(first.Offset);
    Check(resized is { Columns: 100, Rows: 30, Gap: false } && resized.Offset > first.Offset, "resize");
    await cmd.WriteAsync("for /L %i in (1,1,1700) do @echo AL-FILL-0123456789012345678901234567890123456789-%i\r", timeout.Token);
    var advanced = await WaitFor(cmd, f => Contains(f, "AL-FILL-0123456789012345678901234567890123456789-1700"), first.Offset);
    Check(advanced.Gap && advanced.History.Length == 100 && advanced.CursorRow < advanced.Rows,
        "gap, history and cursor");
    Check(!cmd.Snapshot(advanced.Offset).Gap && !cmd.Snapshot(-1).Gap, "fresh cursors");
    Console.WriteLine($"PASS isolated shells and resize {first.Offset}->{resized.Offset}, history {advanced.History.Length}, gap at {advanced.Offset}");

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
    Console.WriteLine("PASS disposing CMD ends its process while PowerShell stays alive");
}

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

static string[] Lines(TerminalFrame frame) =>
    frame.Runs.GroupBy(run => run.Row).Select(row => string.Concat(row.Select(run => run.Text))).ToArray();

static bool Contains(TerminalFrame frame, string token) =>
    Lines(frame).Any(line => line.Contains(token, StringComparison.Ordinal));

static async Task<TerminalFrame> WaitFor(TerminalSession terminal, Func<TerminalFrame, bool> condition, long after = -1)
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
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

static void Check(bool success, string scenario)
{
    if (!success)
        throw new InvalidOperationException(scenario);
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
