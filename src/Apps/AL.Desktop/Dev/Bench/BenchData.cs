using System.Text;

namespace AL.Desktop;

internal enum BenchDataKind { Plain, Ansi, Unicode }

// One generated file. Lines counts every line including the final marker line.
internal sealed record BenchDataFile(BenchDataKind Kind, string Path, long Bytes, int Lines, string Marker);

// Generates the text the throughput test prints. Content is deterministic; the last line is the marker.
internal static class BenchData
{
    internal const string MarkerPrefix = "AL-BENCH-DONE-";
    internal const int MaxColumns = 76;

    internal static string Marker(Guid runId) => MarkerPrefix + runId.ToString("D");

    // Target size of each file per profile (the marker line is added on top).
    internal static long TargetBytes(BenchProfile profile, BenchDataKind kind) => (profile, kind) switch
    {
        (BenchProfile.Quick, BenchDataKind.Unicode) => 256 * 1024,
        (BenchProfile.Quick, _) => 512 * 1024,
        (_, BenchDataKind.Unicode) => 1024 * 1024,
        _ => 2 * 1024 * 1024
    };

    // withBom lets Windows PowerShell detect UTF-8; cmd prints the bytes as they are, so it gets none.
    internal static BenchDataFile Generate(string directory, string name, BenchDataKind kind, long targetBytes,
        string marker, bool withBom)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, name);
        var lines = 0;
        long bytes = 0;
        var encoding = new UTF8Encoding(withBom);
        using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read, 64 * 1024))
        {
            if (withBom) { stream.Write(encoding.GetPreamble()); bytes += encoding.GetPreamble().Length; }
            var buffer = new StringBuilder();
            for (var index = 0; bytes < targetBytes; index++)
            {
                buffer.Append(Line(kind, index)).Append("\r\n");
                lines++;
                if (buffer.Length >= 32 * 1024) bytes += Flush(stream, buffer, encoding);
            }
            buffer.Append(marker).Append("\r\n");
            lines++;
            bytes += Flush(stream, buffer, encoding);
        }
        return new(kind, path, bytes, lines, marker);
    }

    private static long Flush(Stream stream, StringBuilder buffer, Encoding encoding)
    {
        var data = encoding.GetBytes(buffer.ToString());
        stream.Write(data);
        buffer.Clear();
        return data.Length;
    }

    private static readonly string[] Words =
        ["terminal", "render", "buffer", "scroll", "quick", "brown", "fox", "jumps", "over", "lazy", "dog", "session",
         "cursor", "frame", "glyph", "cell", "row", "column", "stream", "latency"];

    private static readonly string[] Wide =
        ["日本語のテキスト", "中文字符测试", "한국어 텍스트", "ĄĆĘŁŃÓŚŹŻ ąćęłńóśźż", "Привет, мир", "αβγδεζηθ ΑΒΓΔ",
         "┌──┬──┐ │▒▒│░░│ └──┴──┘", "→ ← ↑ ↓ ✓ ✗ ★ ☆", "ｆｕｌｌ ｗｉｄｔｈ"];

    internal static string Line(BenchDataKind kind, int index) => kind switch
    {
        BenchDataKind.Ansi => AnsiLine(index),
        BenchDataKind.Unicode => $"{index:000000} {Wide[index % Wide.Length]} {Wide[(index * 7 + 3) % Wide.Length]}",
        _ => $"{index:000000} {Sentence(index, 66)}"
    };

    private static string Sentence(int index, int width)
    {
        var text = new StringBuilder();
        for (var i = 0; text.Length < width; i++)
        {
            var word = Words[(index * 31 + i * 7) % Words.Length];
            if (text.Length + word.Length + 1 > width) break;
            if (text.Length > 0) text.Append(' ');
            text.Append(word);
        }
        return text.ToString();
    }

    private static string AnsiLine(int index)
    {
        var e = '\u001b';
        var color = 31 + index % 7;
        var palette = 16 + index * 13 % 216;
        var red = index * 37 % 256;
        var green = index * 53 % 256;
        var blue = index * 71 % 256;
        return $"{e}[1m{index:000000}{e}[0m {e}[{color}m{Sentence(index, 18)}{e}[0m " +
               $"{e}[38;5;{palette}m{Sentence(index + 1, 18)}{e}[0m {e}[38;2;{red};{green};{blue}m{Sentence(index + 2, 18)}{e}[4m!{e}[0m";
    }
}
