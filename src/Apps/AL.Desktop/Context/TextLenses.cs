using System.Globalization;
using System.Text;
using System.Text.Json;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed record LensResult(string Title, string Body, Color? Color = null);

/// <summary>Pure detectors. Opening a menu must never touch a process, the disk or a network.</summary>
internal static class TextLenses
{
    internal static IEnumerable<LensResult> Detect(string value)
    {
        if (value.Length is 0 or > 131072) yield break;
        if (value.StartsWith("HTTP/", StringComparison.OrdinalIgnoreCase))
            yield return new("Inspect HTTP response", HttpResponse(value));
        if (value.Length > 4096) yield break;
        if (Swatch(value) is { } color)
            yield return new("Inspect color", $"#{color.R:X2}{color.G:X2}{color.B:X2}\n" +
                $"rgb({color.R}, {color.G}, {color.B})\nHSL   {color.ToHsl().H:F1}°   {color.ToHsl().S:P0}   {color.ToHsl().L:P0}", color);
        if (value.Length is 10 or 13 && value.All(char.IsAsciiDigit) && long.TryParse(value, out var stamp))
        {
            var date = value.Length == 10 ? DateTimeOffset.FromUnixTimeSeconds(stamp)
                : DateTimeOffset.FromUnixTimeMilliseconds(stamp);
            yield return new("Inspect Unix timestamp",
                $"Unix    {value}\nUTC     {date.UtcDateTime:yyyy-MM-dd HH:mm:ss.fff}\nLocal   {date.ToLocalTime():yyyy-MM-dd HH:mm:ss.fff zzz}");
        }
        if (Translate(value) is { } paths) yield return new("Translate path", paths);
    }

    internal static string? Translate(string value)
    {
        var path = value.Trim('"', '\'').Replace('\\', '/');
        if (path.StartsWith("/mnt/", StringComparison.Ordinal)) path = path[4..];
        if (path.Length < 3) return null;
        var drive = path[0] == '/' && path[2] == '/' ? path[1] :
            path[1] == ':' && path[2] == '/' ? path[0] : '\0';
        if (!char.IsAsciiLetter(drive) || path.Any(char.IsControl)) return null;
        var folder = path[3..];
        var lower = char.ToLowerInvariant(drive);
        return $"Windows    {char.ToUpperInvariant(drive)}:\\{folder.Replace('/', '\\')}\n" +
            $"WSL        /mnt/{lower}/{folder}\nGit Bash   /{lower}/{folder}";
    }

    internal static Color? Swatch(string value)
    {
        if (value.Length is 4 or 7 && value[0] == '#' && value.Skip(1).All(char.IsAsciiHexDigit) &&
            Color.TryParse(value, out var result)) return result;
        if (value.Length is < 10 or > 40 || !value.StartsWith("rgb(", StringComparison.OrdinalIgnoreCase) || value[^1] != ')')
            return null;
        var parts = value[4..^1].Split(',', StringSplitOptions.TrimEntries);
        return parts.Length == 3 && byte.TryParse(parts[0], out var r) && byte.TryParse(parts[1], out var g)
            && byte.TryParse(parts[2], out var b) ? Color.FromRgb(r, g, b) : null;
    }

    internal static bool IsCommit(string value) => value.Length is >= 7 and <= 40 && value.All(char.IsAsciiHexDigit);

    private static string HttpResponse(string value)
    {
        var parts = value.ReplaceLineEndings("\n").Split("\n\n", 2);
        var headers = parts[0].Split('\n', 2);
        var body = parts.ElementAtOrDefault(1) ?? "";
        if (body.TrimStart().StartsWith('{') || body.TrimStart().StartsWith('['))
        {
            try
            {
                using var document = JsonDocument.Parse(body, new JsonDocumentOptions { MaxDepth = 48 });
                using var output = new MemoryStream();
                using (var writer = new Utf8JsonWriter(output, new JsonWriterOptions { Indented = true }))
                    document.WriteTo(writer);
                if (output.Length < 300000) body = Encoding.UTF8.GetString(output.ToArray());
            }
            catch (JsonException) { }
        }
        return $"{headers[0]}\n\nHEADERS\n{headers.ElementAtOrDefault(1)}\n\nBODY\n{body}";
    }
}
