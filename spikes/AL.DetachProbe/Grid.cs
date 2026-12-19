using Devolutions.Terminal.Core;
using System.Text;
using System.Text.RegularExpressions;

namespace AL.PtyProbe;

internal sealed record View(string[] Lines, int X, int Y, int History, long Tick)
{
    internal bool Contains(string token) => Lines.Any(row => row.Contains(token, StringComparison.Ordinal));
}

internal sealed class Grid : IDisposable
{
    private readonly TerminalEngine terminal = new(90, 24, 100);
    internal void Feed(ReadOnlySpan<byte> bytes) => terminal.Feed(bytes);

    internal View Current()
    {
        if (terminal.AlternateBufferActive || terminal.HistoryCount > 100)
            throw new InvalidDataException("Unexpected buffer or history");
        var lines = new string[24];
        var text = new StringBuilder(90);
        for (int y = 0; y < 24; y++)
        {
            var row = terminal.Buffer.GetRow(y);
            text.Clear();
            for (int x = 0; x < 90; x++)
            {
                string? cell = row[x].Text;
                text.Append(string.IsNullOrEmpty(cell) ? " " : cell);
            }
            lines[y] = text.ToString();
        }
        var match = Regex.Match(string.Join("\n", lines), @"DETACH-TICK:(\d+):READY", RegexOptions.RightToLeft);
        return new(lines, terminal.CursorX, terminal.CursorY, terminal.HistoryCount,
            match.Success ? long.Parse(match.Groups[1].Value) : 0);
    }

    public void Dispose() => terminal.Dispose();
}
