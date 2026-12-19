using System.Security.Cryptography;
using XTerm;
using XTerm.Options;

namespace AL.VtProbe;

internal static class Replay
{
    public static Terminal Open(int cols, int rows, ReadOnlySpan<byte> data, bool split)
    {
        var terminal = new Terminal(new TerminalOptions { Cols = cols, Rows = rows });
        Feed(terminal, data, split);
        return terminal;
    }

    public static void Feed(Terminal terminal, ReadOnlySpan<byte> data, bool split)
    {
        if (split)
        {
            for (int i = 0; i < data.Length; i++)
                terminal.Write(data.Slice(i, 1));
        }
        else
            terminal.Write(data);
    }

    public static bool Compare(string path, int cols, int rows)
    {
        var data = File.ReadAllBytes(path);
        using var whole = Open(cols, rows, data, false);
        using var split = Open(cols, rows, data, true);
        string baseline = Fingerprint(whole);
        string fragmented = Fingerprint(split);
        Console.WriteLine($"size={cols}x{rows} bytes={data.Length} sha256={Convert.ToHexString(SHA256.HashData(data))}");
        Console.WriteLine($"whole={baseline} split={fragmented}");
        return data.Length > 0 && baseline == fragmented;
    }

    public static string Fingerprint(Terminal terminal)
    {
        using var bytes = new MemoryStream();
        using var writer = new BinaryWriter(bytes);
        var buffer = terminal.Buffer;
        writer.Write(terminal.IsAlternateBufferActive);
        writer.Write(buffer.X);
        writer.Write(buffer.Y);
        for (int y = 0; y < terminal.Rows; y++)
        {
            var line = terminal.Row(y);
            for (int x = 0; x < terminal.Cols; x++)
            {
                var cell = line[x];
                writer.Write(cell.Content);
                writer.Write(cell.Width);
                writer.Write(cell.Attributes.GetFgColorMode());
                writer.Write(cell.Attributes.GetFgColor());
                writer.Write(cell.Attributes.GetBgColorMode());
                writer.Write(cell.Attributes.GetBgColor());
            }
        }
        return Convert.ToHexString(SHA256.HashData(bytes.ToArray()));
    }
}
