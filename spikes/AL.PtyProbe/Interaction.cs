using System.Text;

namespace AL.PtyProbe;

internal static class Interaction
{
    internal static void Run(Driver shell, Driver tui)
    {
        shell.Ready("PS-READY-90x24");
        tui.Ready("TUI-READY-80x25");
        // Construct replies in the shell. Echoed commands cannot satisfy these expectations.
        shell.Exchange("'PS-' + 'Łódźλ'\r", "PS-Łódźλ");
        tui.Exchange("żółćΩ\r", "TUI-REPLY-żółćΩ-80x25");

        shell.Resize(105, 30);
        tui.Resize(100, 28);
        shell.Exchange("'PS-'+[Console]::WindowWidth+'x'+[Console]::WindowHeight\r", "PS-105x30");
        tui.Exchange("size\r", "TUI-RESIZED-100x28");

        shell.Exchange("'PS-'+'BUSY'; Start-Sleep 12; 'PS-'+'FINISHED'\r", "PS-BUSY");
        shell.Exchange("\u0003", "AL>");
        shell.Exchange("'PS-'+'RESUMED'\r", "PS-RESUMED");
        tui.Exchange("\u0003", "TUI-INTERRUPTED-100x28");
        tui.Exchange("quit\r", "TUI-BYE-100x28");
        tui.Exit("confirm\r");
        shell.Exit("exit 0\r");
    }

    internal static void CheckIsolation(byte[] shell, byte[] tui)
    {
        Check(shell, "żółćΩ", "TUI-", "PS-FINISHED");
        Check(tui, "Łódźλ", "PS-");
    }

    private static void Check(byte[] bytes, params string[] forbidden)
    {
        var text = new UTF8Encoding(false, true).GetString(bytes);
        foreach (var token in forbidden)
            if (text.Contains(token, StringComparison.Ordinal))
                throw new InvalidDataException($"Unexpected output {token}");
    }
}
