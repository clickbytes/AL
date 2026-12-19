using AL.Session.Client;
using AL.Session.Contracts;
using System.Diagnostics;
using System.Text;

namespace AL.SessionProbe;

internal static class TerminalChecks
{
    internal static async Task RunAsync(CancellationToken ct)
    {
        await using var a = await SessionClient.OpenAsync(ct);
        await using var b = await SessionClient.OpenAsync(ct);
        Require((await a.ListAsync(ct)).Length == 0, "fresh");
        var shells = await a.ShellsAsync(ct);
        Require(shells.Contains("cmd") && shells.Contains("powershell"), "shell_list");
        if (shells.Contains("pwsh"))
        {
            var installed = await a.CreateAsync("pwsh", 110, 30, ct);
            var prompt = new Fixture(a, installed, ct);
            await prompt.UntilAsync(f => Rows(f).Any(line => line.TrimEnd().EndsWith('>')), "pwsh_prompt");
            await prompt.SendAsync("'AL-PWSH-' + $PSVersionTable.PSVersion.Major");
            await prompt.UntilAsync(f => Contains(f, "AL-PWSH-7"), "pwsh_echo");
            await a.CloseAsync(installed.Id, installed.Epoch, ct);
            Console.WriteLine("PASS installed_powershell_7");
        }
        var cmd = await a.CreateAsync("cmd", 110, 30, ct);
        var ps = await b.CreateAsync("powershell", 110, 30, ct);
        using var rootA = Process.GetProcessById(cmd.ProcessId);
        using var rootB = Process.GetProcessById(ps.ProcessId);
        _ = rootA.SafeHandle;
        _ = rootB.SafeHandle;
        Require(cmd.Id != ps.Id && cmd.ProcessId != ps.ProcessId && (await b.ListAsync(ct)).Length == 2, "distinct");
        var left = new Fixture(a, cmd, ct);
        var right = new Fixture(b, ps, ct);

        await Task.WhenAll(left.StartAsync("A"), right.StartAsync("B"));
        await Task.WhenAll(left.KeyAsync("LEFT"), right.KeyAsync("RIGHT"));
        var first = await left.SnapshotAsync();
        var other = await right.SnapshotAsync();
        Require(!Contains(first, "RIGHT") && !Contains(other, "LEFT"), "isolation");
        Console.WriteLine("PASS distinct_cmd_and_powershell");
        await left.SendAsync("flood");
        var fragmented = await left.UntilAsync(f => Contains(f, "RED"), "fragmented");
        Require(Contains(fragmented, "[A] 中文 é"), "unicode");
        Require(fragmented.Runs.Any(r => r.Text.Contains("RED", StringComparison.Ordinal) &&
            (r.Foreground >> 16) > (r.Foreground & 255)), "red");
        Console.WriteLine("PASS utf8_wide_combining_red");

        int resizes = 0;
        foreach (var (columns, rows) in new[] { (81, 26), (110, 31), (65, 20), (100, 28), (143, 40), (90, 25) })
        {
            await a.ResizeAsync(cmd.Id, cmd.Epoch, columns, rows, ct);
            await left.SendAsync("size");
            await left.UntilAsync(f => f.Rows == rows && f.Columns == columns &&
                Contains(f, $"SIZE {columns}x{rows}"), "resize");
            resizes++;
        }
        var tail = await left.FromAsync(first.Offset);
        CheckContinuity(tail, first.Offset);
        Require(tail.Changes!.Count(change => change.Columns > 0) == resizes, "resize_count");
        Console.WriteLine($"PASS short_tail start={first.Offset} end={tail.Offset} changes={tail.Changes!.Length} resizes={resizes}");

        await b.AttachAsync(cmd.Id, ct);
        await left.SendAsync("alt-enter");
        await Task.Delay(250, ct);
        var observed = await left.FromAsync(tail.Offset);
        var raw = Encoding.UTF8.GetString(observed.Changes!.SelectMany(x => x.Bytes).ToArray());
        Console.WriteLine($"ALT at={observed.Offset} flag={observed.Alternate} begin={Contains(observed, "ALT SCREEN BEGIN")} " +
            $"decset={raw.Contains("[?1049h", StringComparison.Ordinal)} reset={raw.Contains("[?1049l", StringComparison.Ordinal)} " +
            $"marker={raw.Contains("ALT SCREEN BEGIN", StringComparison.Ordinal)} unknown={Contains(observed, "UNKNOWN")}");
        var alternate = await left.UntilAsync(f => f.Alternate && Contains(f, "ALT SCREEN BEGIN"), "alt_enter");
        await CompareAsync(b, cmd.Id, alternate, ct);
        await left.SendAsync("overflow");
        await left.UntilAsync(f => f.Alternate && Contains(f, "OVERFLOW END 262144"), "alt_overflow");
        var altGap = (await b.ReadAsync(cmd.Id, alternate.Offset, ct)).Frame!;
        Require(altGap.Alternate && altGap.Gap && altGap.Offset - alternate.Offset > 65536 &&
            altGap.Changes is { Length: 0 } && altGap.History.SequenceEqual(alternate.History), "alt_gap");
        await CompareAsync(a, cmd.Id, altGap, ct);
        Console.WriteLine($"PASS alternate_gap start={alternate.Offset} snapshot={altGap.Offset}");
        await left.SendAsync("alt-leave");
        var main = await left.UntilAsync(f => !f.Alternate && Contains(f, "ALT SCREEN END"), "alt_leave");
        Require(Contains(main, "SIZE 90x25"), "restore_main");
        await CompareAsync(b, cmd.Id, main, ct);
        Console.WriteLine($"PASS alternate={alternate.Offset} main={main.Offset}");

        await left.SendAsync("overflow");
        await left.UntilAsync(f => Contains(f, "OVERFLOW END 262144"), "overflow");
        var gap = (await b.ReadAsync(cmd.Id, main.Offset, ct)).Frame!;
        Require(gap.Gap && gap.Offset - main.Offset > 65536 && gap.Changes is { Length: 0 }, "gap");
        Require(gap.History.Length == 100 && !gap.Alternate && Contains(gap, "OVERFLOW END 262144"), "bounded");
        await CompareAsync(a, cmd.Id, gap, ct);
        await left.KeyAsync("AFTER_GAP");
        var post = (await b.ReadAsync(cmd.Id, gap.Offset, ct)).Frame!;
        CheckContinuity(post, gap.Offset);
        Require(Contains(post, "KEY ACK AFTER_GAP"), "after_gap");
        Console.WriteLine($"PASS bounded_gap start={main.Offset} snapshot={gap.Offset} next={post.Offset} history={gap.History.Length}");

        await right.SendAsync("quit");
        await right.UntilAsync(f => Contains(f, "EXIT clean"), "fixture_quit");
        await right.SendAsync("'CTRL'+'-READY'; while ($true) { Start-Sleep 1 }");
        await right.UntilAsync(f => Contains(f, "CTRL-READY"), "ctrl_ready");
        await b.WriteAsync(ps.Id, ps.Epoch, "\u0003", ct);
        await right.UntilAsync(f => Rows(f).Any(line => line.StartsWith("PS ", StringComparison.Ordinal)
            && line.TrimEnd().EndsWith('>')), "prompt");
        await right.SendAsync("'CTRL'+'-RETURN'");
        await right.UntilAsync(f => Contains(f, "CTRL-RETURN"), "ctrl_return");
        Console.WriteLine("PASS interrupt_and_fresh_input");
        await a.CloseAsync(cmd.Id, cmd.Epoch, ct);
        await b.CloseAsync(ps.Id, ps.Epoch, ct);
        await Task.WhenAll(rootA.WaitForExitAsync(ct), rootB.WaitForExitAsync(ct));
        Require((await a.ListAsync(ct)).Length == 0, "empty");
        Console.WriteLine("PASS closed_both");
    }

    private static void CheckContinuity(TerminalFrame frame, long start)
    {
        Require(!frame.Gap && frame.Changes is { Length: > 0 }, "tail");
        foreach (var change in frame.Changes!)
        {
            if (change.Bytes.Length != 0)
                start += change.Bytes.Length;
            else
            {
                Require(change.Rows > 0 && change.Columns > 0, "resize_entry");
                start++;
            }
            Require(change.Offset == start, "offset");
        }
        Require(start == frame.Offset, "terminal_offset");
    }

    private static async Task CompareAsync(SessionClient client, Guid id, TerminalFrame expected, CancellationToken ct)
    {
        var actual = (await client.ReadAsync(id, -1, ct)).Frame!;
        Require(actual.Offset == expected.Offset, "comparison_offset");
        Require(actual.CursorColumn == expected.CursorColumn && actual.CursorRow == expected.CursorRow &&
            actual.CursorVisible == expected.CursorVisible && actual.Rows == expected.Rows && actual.Columns == expected.Columns &&
            actual.ApplicationCursor == expected.ApplicationCursor && actual.BracketedPaste == expected.BracketedPaste &&
            actual.Alternate == expected.Alternate, "state");
        Require(actual.History.SequenceEqual(expected.History), "history");
        Require(actual.Runs.Length == expected.Runs.Length, "run_count");
        for (int i = 0; i < actual.Runs.Length; i++)
        {
            var a = actual.Runs[i];
            var b = expected.Runs[i];
            Require((a with { CellWidths = null }) == (b with { CellWidths = null }) &&
                (a.CellWidths ?? []).SequenceEqual(b.CellWidths ?? []), $"run_{i}");
        }
    }

    private static void Require(bool ok, string step)
    {
        if (!ok) throw new InvalidOperationException("pty_" + step);
    }

    private static bool Contains(TerminalFrame frame, string marker) =>
        Rows(frame).Any(line => line.Contains(marker, StringComparison.Ordinal));

    private static IEnumerable<string> Rows(TerminalFrame frame) =>
        frame.Runs.GroupBy(r => r.Row).Select(group =>
            string.Concat(group.OrderBy(r => r.Column).Select(r => r.Text)).Normalize(NormalizationForm.FormC));

    private sealed class Fixture(SessionClient client, SessionInfo session, CancellationToken ct)
    {
        public async Task StartAsync(string token)
        {
            await UntilAsync(f => Rows(f).Any(line => line.TrimEnd().EndsWith('>')), "prompt_" + token);
            await SendAsync($".\\TerminalFixture.exe {token}");
            await UntilAsync(f => Contains(f, $"FIXTURE READY token={token}"), "fixture_" + token);
        }

        public async Task KeyAsync(string key)
        {
            await SendAsync("key " + key);
            await UntilAsync(f => Contains(f, "KEY ACK " + key), "key_ack");
        }

        public Task SendAsync(string line) => client.WriteAsync(session.Id, session.Epoch, line + "\r", ct);

        public Task<TerminalFrame> SnapshotAsync() => FromAsync(-1);
        public async Task<TerminalFrame> FromAsync(long offset) =>
            (await client.ReadAsync(session.Id, offset, ct)).Frame ?? throw new InvalidOperationException("pty_no_change");

        public async Task<TerminalFrame> UntilAsync(Func<TerminalFrame, bool> predicate, string step)
        {
            long start = Stopwatch.GetTimestamp();
            long after = -1;
            while (Stopwatch.GetElapsedTime(start).TotalSeconds < 10)
            {
                var response = await client.ReadAsync(session.Id, after, ct);
                if (response.Frame is { } frame)
                {
                    if (predicate(frame)) return frame;
                    after = frame.Offset;
                }
                await Task.Delay(20, ct);
            }
            throw new InvalidOperationException("pty_timeout_" + step);
        }
    }
}
