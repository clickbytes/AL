using System.Diagnostics;

namespace AL.Bench;

/// <summary>A cmd shell in a terminal, whether the host of AL runs it or not.</summary>
internal interface IShellTerminal : IAsyncDisposable
{
    Task SendAsync(string input, CancellationToken ct);

    /// <summary>Returns the first of the markers that the terminal prints from now on.</summary>
    Task<string> WaitForAsync(string[] markers, CancellationToken ct);

    /// <summary>What the terminal showed last, to explain a command that failed.</summary>
    Task<string> RecentAsync(CancellationToken ct);
}

/// <summary>Times a command from its Enter to the line that the shell prints after it.</summary>
internal static class Measurement
{
    internal const string Ready = "ALBENCH-READY", Succeeded = "ALBENCH-OK", Failed = "ALBENCH-FAIL";
    internal const int Columns = 120, Rows = 30;

    internal static async Task<(double Seconds, bool Succeeded)> RunAsync(IShellTerminal terminal, string command,
        CancellationToken ct)
    {
        await terminal.SendAsync($"echo {Typed(Ready)}\r", ct);
        await terminal.WaitForAsync([Ready], ct);
        var start = Stopwatch.GetTimestamp();
        await terminal.SendAsync($"{command} && echo {Typed(Succeeded)} || echo {Typed(Failed)}\r", ct);
        var found = await terminal.WaitForAsync([Succeeded, Failed], ct);
        return (Stopwatch.GetElapsedTime(start).TotalSeconds, found == Succeeded);
    }

    // cmd drops the caret when it runs the line, so the echo of the typed input is never taken for the marker.
    internal static string Typed(string marker) => marker.Replace("-", "^-", StringComparison.Ordinal);
}
