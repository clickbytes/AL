using System.Diagnostics;
using System.Text;
using AL.Terminal;

internal static class HistoryChecks
{
    internal static void Run()
    {
        Paging();
        using var screen = new TerminalScreen(32, 3);
        Require(screen.Snapshot(-1).History.Length == 0, "fresh history");
        screen.Feed("one\r\n界\e[8msecret\e[28m\r\nthree\r\nfour\r\nfive"u8);
        var first = screen.Snapshot(-1);
        Require(first.History.SequenceEqual(["one", "界"]), "wide and hidden text");
        first.History[0] = "overwritten";
        var again = screen.Snapshot(first.Offset);
        Require(again.History.SequenceEqual(["one", "界"]) &&
            again.Runs.Any(run => run.Text.StartsWith("three", StringComparison.Ordinal)),
            "independent snapshots and restored viewport");
        screen.Feed("\e[?1049hother"u8);
        var alternate = screen.Snapshot(-1);
        Require(alternate.Alternate && alternate.History.SequenceEqual(again.History),
            "alternate screen retains main history");
        screen.Feed("\e[?1049l"u8);
        screen.Feed(Encoding.UTF8.GetBytes(string.Concat(
            Enumerable.Range(0, 110).Select(i => $"\r\nrow{i}"))));
        var full = screen.Snapshot(-1);
        Require(full.History.SequenceEqual(Enumerable.Range(7, 100).Select(i => $"row{i}")),
            "bounded history order");
        screen.Feed("\r\nrow110"u8);
        Require(screen.Snapshot(full.Offset).History.SequenceEqual(
            Enumerable.Range(8, 100).Select(i => $"row{i}")), "history rotates at constant count");
        screen.Resize(32, 5);
        var resized = screen.Snapshot(-1);
        Require(resized.Rows == 5 && resized.History.Length <= 100 &&
            resized.Runs.Any(run => run.Text.StartsWith("row110", StringComparison.Ordinal)),
            "resized viewport");
    }

    private static void Paging()
    {
        using var screen = new TerminalScreen(32, 3);
        screen.Feed(Encoding.UTF8.GetBytes(string.Concat(Enumerable.Range(0, 9000)
            .Select(i => i == 25 ? "needle界\r\n" : "same\r\n"))));
        var frame = screen.Snapshot(-1);
        Require(frame.History.Length == 100, "routine tail");
        var page = screen.ReadPage(frame.Offset, 100, 100);
        Require(page.Total == 8998 && page.First == 8798 && page.Rows.Length == 100, "page bounds");
        page.Rows[0] = "changed";
        screen.Feed("new\r\n"u8);
        Require(screen.ReadPage(frame.Offset, 100, 100).Rows[0] == "same", "immutable reader snapshot");
        Require(screen.ReadPage(frame.Offset, page.Total - 100, 100).Rows[25] == "needle界", "earliest marker");
        screen.Feed(Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("next\r\n", 2000))));
        var latest = screen.ReadPage(screen.Offset, 9900, 100);
        Require(latest.Total == 10000 && latest.First == 0 && !latest.Rows.Contains("needle界"), "retention overflow");
        Require(screen.ReadPage(frame.Offset, 100, 100).Evicted, "superseded cursor");
        var old = screen.Offset;
        screen.Resize(20, 4);
        Require(screen.ReadPage(old, 0, 100).Evicted, "reflow expires cursor");
        screen.Feed("\e[?1049h"u8);
        Require(screen.ReadPage(screen.Offset, 0, 100).Evicted, "no alternate history");
        using var boundary = new TerminalScreen(32, 3);
        boundary.Feed(Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("line\r\n", 102))));
        Require(boundary.ReadPage(boundary.Offset, 100, 100).Rows.Length == 0, "100");
        boundary.Feed("new\r\n"u8);
        Require(boundary.ReadPage(boundary.Offset, 100, 100).Rows.Length == 1, "101");
    }

    internal static void MeasureCapacity()
    {
        var bytes = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat(new string('x', 78) + "\r\n", 10100)));
        foreach (var cap in new[] { 100, 1000, 10000 })
        foreach (var n in new[] { 1, 8 })
            MeasureGroup(bytes, cap, n);

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static void MeasureGroup(byte[] bytes, int cap, int n)
        {
            long baseline = GC.GetTotalMemory(true);
            var screens = new TerminalScreen[n];
            for (int i = 0; i < n; i++)
            {
                var screen = screens[i] = new(80, 25, cap);
                screen.Feed(bytes);
                Require(screen.Snapshot(-1).History.Length == 100, "short frame");
            }
            long after = GC.GetTotalMemory(true);
            var begin = Stopwatch.GetTimestamp();
            foreach (var screen in screens)
                Require(screen.ReadPage(screen.Offset, 0, 100).Total == cap, "capacity");
            var elapsed = Stopwatch.GetElapsedTime(begin);
            Console.WriteLine($"grid=80x25 capacity={cap} n={n} managedBytes={after-baseline} pageBytes={GC.GetTotalMemory(true)-after} firstPageMs={elapsed.TotalMilliseconds/n:F2}");
            foreach (var screen in screens) screen.Dispose();
        }
    }

    internal static void Measure()
    {
        foreach (bool advance in new[] { true, false })
        {
            using var screen = new TerminalScreen(198, 46);
            var line = Encoding.UTF8.GetBytes(new string('x', 150) + "\r\n");
            for (int i = 0; i < 160; i++) screen.Feed(line);
            for (int i = 0; i < 32; i++) Sample();
            const int count = 200;
            long start = Stopwatch.GetTimestamp();
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < count; i++) Sample();
            bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
            var elapsed = Stopwatch.GetElapsedTime(start);
            Console.WriteLine($"history advance={advance} n={count} bytes/sample={bytes / count} us/sample={elapsed.TotalMicroseconds / count:F1}");

            void Sample()
            {
                var previous = screen.Offset;
                if (advance) screen.Feed(line);
                var frame = screen.Snapshot(previous);
                Require(frame.History.Length == 100 && !frame.Gap, "history sample");
            }
        }
    }

    private static void Require(bool ok, string step)
    {
        if (!ok) throw new InvalidOperationException(step);
    }
}
