using System.Diagnostics;
using System.Text.Json;

namespace AL.PtyProbe;

internal sealed record Return(int Index, double Target, double At, VisitReport Client,
    long AtExit, int ExitOffset, long Detached, int DetachedOffset, long OwnerPrivate, int OwnerHandles);

internal sealed class Schedule(ConPty pty, Func<Descriptor> verify)
{
    internal static void Record<T>(string kind, T data) =>
        Console.WriteLine(JsonSerializer.Serialize(new { Kind = kind, Data = data }));

    internal async Task Run(bool brief)
    {
        Descriptor saved = verify();
        var visitor = new Visit(pty, verify);
        var request = new Hello(1, saved, 0, 1, 'a');
        (Hello Hello, string Reason)[] invalid =
        [
            (request with { Version = 2 }, "version"),
            (request with { Reference = saved with { Generation = 2 } }, "identity"),
            (request with { Reference = saved with { Session = Guid.NewGuid() } }, "identity"),
            (request with { Offset = int.MaxValue }, "cursor"),
            (request with { Step = 0 }, "sequence")
        ];
        foreach (var (bad, expected) in invalid)
        {
            var denied = await visitor.Run(bad, 1, false);
            Record("refusal", denied);
            if (denied.Status != expected) throw new InvalidDataException("Invalid attachment accepted");
        }

        long last = 0;
        int offset = 0;
        var clock = Stopwatch.StartNew();
        using var owner = Process.GetCurrentProcess();
        for (int i = 0; i <= (brief ? 2 : 30); i++)
        {
            int target = brief ? new[] { 0, 3, 42 }[i] : i / 2 * 120 + i % 2 * 10;
            while (target * 1000 - clock.ElapsedMilliseconds > 0)
                await Task.Delay(Math.Max(1, (int)(target * 1000 - clock.ElapsedMilliseconds)));
            double at = clock.Elapsed.TotalSeconds;
            if (at - target > 5) throw new TimeoutException("Launch missed deadline");
            char key = "abcdefghijklmnopqrstuvwxyzABCDE"[i];
            bool crash = i % 2 == 1;
            var client = await visitor.Run(new(1, saved, offset, i + 1, key), i + 1, crash);
            if (client.Status != "ok" || client.Welcome!.Screen.Tick < last)
                throw new InvalidDataException("Continuity");
            // Only normal disconnection updates the remembered cursor in this test driver.
            if (!crash) offset = client.Applied!.Value;
            var output = pty.Output;
            var (exitTick, exitOffset) = output.Progress();
            var next = output.WaitPast(exitTick);
            last = next.Tick;
            if (verify() != saved) throw new InvalidDataException("Changed process");
            owner.Refresh();
            Record("return", new Return(i, target, at, client, exitTick, exitOffset, last, next.Offset,
                owner.PrivateMemorySize64, owner.HandleCount));
        }
    }
}
