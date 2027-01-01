using System.Text;
using System.Text.Json;

namespace AL.Desktop;

internal abstract record QuickDocument(string Summary);
internal enum QuickTextKind { Plain, Log, Markdown, Code }
internal sealed record QuickText(string Text, QuickTextKind Kind, string Caption) : QuickDocument(Caption);

/// <summary>Reads local data without invoking a viewer, expanding an archive or following a document link.</summary>
internal static class QuickLookReader
{
    internal const int TextLimit = 64 * 1024;
    private const int ImageLimit = 16 * 1024 * 1024;

    internal static QuickDocument Load(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        using var stream = Open(path);
        if (ext == ".zip") return QuickTable.Zip(stream);
        if (ext is ".jpg" or ".jpeg" or ".png" or ".gif" or ".webp" or ".bmp" or ".ico")
        {
            var length = stream.Length;
            if (length is <= 0 or > ImageLimit)
                throw new InvalidDataException("Images must be nonempty and no larger than 16 MiB.");
            var bytes = new byte[(int)length];
            stream.ReadExactly(bytes);
            return QuickImage.Decode(bytes);
        }

        if (ext is ".log" or ".txt") return Log(stream, ext == ".log");
        var (text, clipped) = Read(stream, false);
        if (text.Contains('\0')) return Message("Binary file. Text preview is unavailable.");
        if (text.Length == 0) return Message("Empty file");
        if (ext is ".csv" or ".tsv") return QuickTable.Delimited(text, ext == ".csv" ? ',' : '\t', clipped);
        if (!clipped)
        {
            if (ext == ".json") return Json(text);
            if (ext == ".svg") return StaticSvg.Render(text);
        }

        var kind = ext switch
        {
            ".md" or ".markdown" => QuickTextKind.Markdown,
            ".c" or ".h" or ".cpp" or ".hpp" or ".cs" or ".fs" or ".java" or ".kt" or ".js" or ".jsx"
                or ".ts" or ".tsx" or ".py" or ".rs" or ".go" or ".rb" or ".ps1" or ".sh" or ".sql"
                or ".css" or ".json" or ".yml" or ".yaml" or ".toml" or ".xml" or ".svg" or ".html"
                or ".csproj" or ".axaml" or ".xaml" => QuickTextKind.Code,
            _ => QuickTextKind.Plain
        };
        return new QuickText(text, kind, kind + (clipped ? " · First 64K characters" : ""));
    }

    internal static QuickDocument Json(string text)
    {
        if (text.Length > TextLimit) return Message("JSON selection exceeds 64K characters.");
        try { return QuickJson.Parse(text); }
        catch (JsonException failure)
        {
            return new QuickText(text, QuickTextKind.Code, $"Invalid JSON near line {failure.LineNumber + 1} · Showing source");
        }
        catch (InvalidOperationException)
        {
            // JsonDocument defers decoding escaped property names until they are read.
            return new QuickText(text, QuickTextKind.Code, "Invalid JSON text · Showing source");
        }
    }

    internal static QuickText Message(string message) => new(message, QuickTextKind.Plain, "Preview");

    internal static QuickText Tail(string path)
    {
        using var stream = Open(path);
        return Log(stream, true);
    }

    private static FileStream Open(string path)
    {
        LocalFiles.CheckFile(path);
        return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
    }

    private static QuickText Log(Stream stream, bool tail)
    {
        var (text, clipped) = Read(stream, tail);
        if (text.Contains('\0')) return Message("Binary file. Text preview is unavailable.");
        return new QuickText(text, QuickTextKind.Log,
            clipped ? tail ? "Last 64 KiB" : "First 64K characters" : "Text");
    }

    private static (string Text, bool Clipped) Read(Stream stream, bool tail)
    {
        var skip = tail ? Math.Max(0, stream.Length - TextLimit) : 0;
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
        var preceding = skip > 0 ? SeekTail(reader, skip) : "\n";
        var buffer = new char[TextLimit + 1];
        var length = reader.ReadBlock(buffer, 0, buffer.Length);
        var clipped = length > TextLimit || skip > 0;
        var text = new string(buffer, 0, Math.Min(length, TextLimit));
        if (preceding == "\r" && text.StartsWith('\n')) text = text[1..];
        else if (preceding is not ("\n" or "\r"))
        {
            var end = text.AsSpan().IndexOfAny('\r', '\n');
            if (end >= 0)
            {
                var next = end + (text.AsSpan(end).StartsWith("\r\n") ? 2 : 1);
                if (next < text.Length) text = text[next..];
            }
        }
        return (text, clipped);
    }

    // Read the code unit just before the tail so a complete first line survives a size boundary.
    private static string SeekTail(StreamReader reader, long skip)
    {
        _ = reader.Peek();
        var encoding = reader.CurrentEncoding;
        int width = encoding switch { UnicodeEncoding => 2, UTF32Encoding => 4, _ => 1 };
        var start = skip - skip % width;
        reader.DiscardBufferedData();
        var stream = reader.BaseStream;
        if (start <= encoding.Preamble.Length)
        {
            stream.Position = 0;
            Span<byte> prefix = stackalloc byte[encoding.Preamble.Length];
            stream.ReadExactly(prefix);
            if (prefix.SequenceEqual(encoding.Preamble)) return "\n";
        }
        if (start == 0) { stream.Position = 0; return "\n"; }
        stream.Position = start - width;
        Span<byte> unit = stackalloc byte[width];
        stream.ReadExactly(unit);
        return encoding.GetString(unit);
    }
}
