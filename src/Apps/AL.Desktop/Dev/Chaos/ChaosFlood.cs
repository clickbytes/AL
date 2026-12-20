using System.Globalization;
using AL.Session.Contracts;

namespace AL.Desktop;

// Builds the built-in shell commands that print a continuous stream, and judges where they may run.
internal static class ChaosFlood
{
    internal const int Small = 100_000;
    internal const int Large = 1_000_000;
    internal const string Interrupt = "\u0003";

    // Printed after the stream. The shell assembles it from pieces, so the typed command never contains it,
    // and the tag keeps an older run's marker still on the screen from ending this run early.
    internal static string Marker(int tag) => $"flood-done-{tag}";

    // Text to type (Enter included), or null when the shell has no built-in flood.
    internal static string? Build(DevShell shell, int lines, int tag) => shell switch
    {
        DevShell.PowerShell when lines > 0 =>
            $"1..{lines} | ForEach-Object {{ \"flood $_ \" + ('x' * 60) }}; \"flood-d\" + \"one-{tag}\"\r",
        DevShell.Cmd when lines > 0 =>
            $"(for /L %i in (1,1,{lines}) do @echo flood %i xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx) & echo flood-d^one-{tag}\r",
        _ => null
    };

    internal static string? Unavailable(DevShell shell, bool canWrite, bool running)
    {
        if (running) return "A flood is already running. Use Dev · Stop flood.";
        if (shell == DevShell.Ssh) return "Flood runs on local PowerShell or cmd, not over SSH.";
        if (shell == DevShell.Other) return "Flood needs a PowerShell or cmd terminal.";
        return canWrite ? null : "This terminal has no input control.";
    }

    // Auto-stop ceiling: Ctrl+C is sent when the stream has not finished by then.
    internal static TimeSpan Ceiling(int lines) => TimeSpan.FromSeconds(60 + lines / 100_000.0 * 120);

    internal static bool IsFinished(TerminalFrame? frame, string marker) =>
        frame is not null && (frame.Runs.Any(run => run.Text.Contains(marker, StringComparison.Ordinal)) ||
            frame.History.Any(line => line.Contains(marker, StringComparison.Ordinal)));

    internal static string Describe(int lines, TimeSpan elapsed) =>
        string.Create(CultureInfo.InvariantCulture,
            $"Flood {lines:N0} lines · {elapsed.TotalSeconds:0.0} s · {lines / Math.Max(elapsed.TotalSeconds, 0.001):N0} lines/s");
}
