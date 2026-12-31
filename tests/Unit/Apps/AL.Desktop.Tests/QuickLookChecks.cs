using System.IO.Compression;
using AL.Desktop;
using SkiaSharp;

internal static class QuickLookChecks
{
    internal static void Run()
    {
        Json();
        Tables();
        Images();
        var root = Directory.CreateTempSubdirectory("al-quick-look-");
        try
        {
            TextAndLogs(root.FullName);
            LogBoundaries(root.FullName);
            root.Delete(recursive: true);
        }
        catch
        {
            Console.Error.WriteLine("Quick Look check data kept in " + root.FullName);
            throw;
        }
        Console.WriteLine("PASS Quick Look images, SVG restrictions, JSON, CSV, ZIP inventory, source and log limits");
    }

    private static void Json()
    {
        var tree = (QuickJson)QuickLookReader.Json("""{"answer":[false,42,"ok"]}""");
        Check(tree.Root.Children.Single().Children[1].Label.Contains("42"), "nested JSON value");
        var many = "[" + string.Join(',', Enumerable.Repeat(1, QuickJson.NodeLimit + 1)) + "]";
        Check(((QuickJson)QuickLookReader.Json(many)).Root.Children.Count == QuickJson.NodeLimit - 1, "bounded JSON tree");
        Check(QuickLookReader.Json("{broken") is QuickText { Kind: QuickTextKind.Code }, "invalid JSON shows source");
        Check(QuickLookReader.Json(new string('[', 50) + new string(']', 50)) is QuickText, "JSON depth");
        Check(QuickLookReader.Json(new string(' ', QuickLookReader.TextLimit + 1)) is QuickText { Kind: QuickTextKind.Plain },
            "large JSON selection");
    }

    private static void Tables()
    {
        var csv = QuickTable.Delimited("a,b,c\r\n\"name, here\",\"first\nsecond\",=1+1\r\n\"a\"\"b\",,", ',');
        Check(csv.Rows.Length == 3 && csv.Rows[1].SequenceEqual(["name, here", "first\nsecond", "=1+1"]) &&
            csv.Rows[2].SequenceEqual(["a\"b", "", ""]), "quoted CSV, record breaks, literal formula and empty fields");
        Check(QuickTable.Delimited(string.Concat(Enumerable.Repeat("x\ty\n", 300)), '\t').Rows.Length == QuickTable.RowLimit,
            "limited TSV");
        Check(QuickTable.Delimited(new string('z', 900), ',').Rows[0][0].EndsWith('…'), "limited cell");
        Check(QuickTable.Delimited("a,b\n\"clipped", ',', partialInput: true).Rows.Length == 1, "partial CSV");
        Refused(() => QuickTable.Delimited("x,\"unfinished", ','), "unclosed quote");
        Refused(() => QuickTable.Delimited("\"x\"suffix", ','), "malformed quote");
        Refused(() => QuickTable.Delimited("a\"b,c", ','), "quote inside unquoted field");

        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var entry = zip.CreateEntry("../not-extracted.txt").Open();
            entry.Write(new byte[64 * 1024]);
        }
        buffer.Position = 0;
        var archive = QuickTable.Zip(buffer);
        Check(archive.Rows.Length == 2 && archive.Rows[1][0] == "../not-extracted.txt" &&
            archive.Rows[1][1] == $"{65536:N0} B", "ZIP metadata only");
        using var malformed = new MemoryStream([1, 2, 3]);
        Refused(() => QuickTable.Zip(malformed), "broken ZIP");
    }

    private static void Images()
    {
        using var vector = StaticSvg.Render("""
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10">
              <g fill="#ff0000"><rect width="8" height="8" /></g>
              <path d="M8 8 L9 8 L9 9 Z" fill="#ffffff"/>
            </svg>
            """);
        Check(vector.Bitmap.GetPixel(10, 10) == SKColors.Red, "rasterized SVG");
        using var bytes = vector.Bitmap.Encode(SKEncodedImageFormat.Png, 100);
        using var raster = QuickImage.Decode(bytes.ToArray());
        Check(raster.Bitmap.GetPixel(10, 10) == SKColors.Red, "PNG decode");
        Refused(() => QuickImage.Decode([1, 2, 3]), "invalid raster data");
        Refused(() => QuickImage.Draw(8192, 8192, "large", _ => { }), "pixel budget");
        Refused(() => StaticSvg.Render("<svg><script>alert()</script></svg>"), "SVG script");
        Refused(() => StaticSvg.Render("<svg><image href='file:///example.png'/></svg>"), "SVG external image");
        Refused(() => StaticSvg.Render("<svg><rect fill='url(http://example.invalid)'/></svg>"), "SVG paint server");
        Refused(() => StaticSvg.Render("<!DOCTYPE svg [<!ENTITY x 'test'>]><svg>&x;</svg>"), "SVG DTD");
        Refused(() => StaticSvg.Render("<svg viewBox='0 0 NaN 50'/>"), "invalid bounds");
        foreach (var attribute in new[] { "display='none'", "visibility='hidden'", "opacity='0'", "fill-opacity='0'", "stroke-opacity='0'" })
            Refused(() => StaticSvg.Render($"<svg><g {attribute}><rect width='100' height='100'/></g></svg>"), "SVG " + attribute);
    }

    private static void TextAndLogs(string root)
    {
        var source = Path.Combine(root, "sample.cs");
        File.WriteAllText(source, "public class Example {}");
        Check(QuickLookReader.Load(source) is QuickText { Kind: QuickTextKind.Code }, "source");
        var readme = Path.Combine(root, "readme.md");
        File.WriteAllText(readme, "# Heading");
        Check(QuickLookReader.Load(readme) is QuickText { Kind: QuickTextKind.Markdown }, "Markdown");

        var path = Path.Combine(root, "changes.txt");
        File.WriteAllText(path, new string('a', QuickLookReader.TextLimit + 100) + "\nError one\nInfo\n");
        var text = (QuickText)QuickLookReader.Load(path);
        Check(text.Kind == QuickTextKind.Log && text.Text.Length == QuickLookReader.TextLimit, "bounded text head");
        File.AppendAllText(path, "ERROR two\n");
        Check(QuickLog.Filter(QuickLookReader.Tail(path).Text, "error").TrimEnd().ReplaceLineEndings("\n") ==
            "Error one\nERROR two", "tail and case-insensitive filtering");
        File.Delete(path);
        File.WriteAllText(path, "new log");
        Check(QuickLookReader.Tail(path).Text == "new log", "rotated log");
        File.WriteAllText(path, new string('x', 40000) + "\nŁódź", System.Text.Encoding.Unicode);
        Check(QuickLookReader.Tail(path).Text == "Łódź", "UTF-16 log tail");
        File.WriteAllText(path, "a\0b");
        Check(QuickLookReader.Load(path) is QuickText { Kind: QuickTextKind.Plain }, "binary text refusal");
    }

    private static void LogBoundaries(string root)
    {
        var path = Path.Combine(root, "boundary.log");
        var tail = "Error\n" + new string('a', QuickLookReader.TextLimit - 6);
        File.WriteAllText(path, "x\n" + tail);
        Check(((QuickText)QuickLookReader.Load(path)).Text == tail &&
            QuickLog.Filter(QuickLookReader.Tail(path).Text, "error").TrimEnd() == "Error", "complete first line at tail boundary");
        File.WriteAllText(path, "x\r\n" + tail[..^1]);
        Check(QuickLookReader.Tail(path).Text == tail[..^1], "tail begins within CRLF");
        File.WriteAllText(path, tail, System.Text.Encoding.UTF8);
        Check(QuickLookReader.Tail(path).Text == tail, "tail starts after UTF-8 BOM");
        var wide = tail[..(QuickLookReader.TextLimit / 2)];
        File.WriteAllText(path, "x\n" + wide, System.Text.Encoding.BigEndianUnicode);
        Check(QuickLookReader.Tail(path).Text == wide, "UTF-16 complete first line at tail boundary");
    }

    private static void Refused(Func<object> read, string message)
    {
        try { (read() as IDisposable)?.Dispose(); }
        catch (Exception failure) when (QuickLook.Expected(failure)) { return; }
        throw new InvalidOperationException("Quick Look did not refuse " + message);
    }

    private static void Check(bool success, string label)
    {
        if (!success) throw new InvalidOperationException("Quick Look check failed for " + label);
    }
}
