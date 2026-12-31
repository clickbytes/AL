using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using SkiaSharp;

namespace AL.Desktop;

/// <summary>Rasterizes only elementary vector geometry. No browser, links, fonts, stylesheets or external resources.</summary>
internal static class StaticSvg
{
    private readonly record struct Style(SKColor Fill, SKColor Stroke, float Width);

    internal static QuickImage Render(string text)
    {
        if (text.Length > QuickLookReader.TextLimit) throw new InvalidDataException("SVG exceeds the preview limit.");
        using var xml = XmlReader.Create(new StringReader(text), new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = QuickLookReader.TextLimit
        });
        var root = XDocument.Load(xml).Root ?? throw Unsupported();
        if (root.Name.LocalName != "svg" || root.Name.NamespaceName is not ("" or "http://www.w3.org/2000/svg"))
            throw Unsupported();
        float[] box = root.Attribute("viewBox") is { } view
            ? Numbers(view.Value) : [0, 0, Size(root, "width", 300), Size(root, "height", 150)];
        if (box.Length != 4 || box[2] is < 0.1f || box[3] is < 0.1f) throw Unsupported();
        float scale = Math.Min(1200 / box[2], 800 / box[3]);
        return QuickImage.Draw(Math.Max(1, (int)Math.Ceiling(box[2] * scale)),
            Math.Max(1, (int)Math.Ceiling(box[3] * scale)), "SVG", bitmap =>
        {
            using var canvas = new SKCanvas(bitmap);
            using var paint = new SKPaint { IsAntialias = true };
            canvas.Clear(SKColors.Transparent);
            canvas.Scale(scale);
            canvas.Translate(-box[0], -box[1]);
            int remaining = 512;
            Draw(root, new(SKColors.Black, SKColors.Transparent, 1), 0);

            void Draw(XElement element, Style parent, int depth)
            {
                if (--remaining < 0 || depth > 16 || element.Name.Namespace != root.Name.Namespace) throw Unsupported();
                foreach (var attribute in element.Attributes())
                {
                    if (attribute.Name.LocalName is "href" or "style" or "transform" or "filter" or "mask" or
                        "display" or "visibility" or "opacity" or "fill-opacity" or "stroke-opacity" ||
                        attribute.Name.LocalName.StartsWith("on", StringComparison.OrdinalIgnoreCase) ||
                        attribute.Value.Contains("url(", StringComparison.OrdinalIgnoreCase)) throw Unsupported();
                }
                var style = new Style(Color(element, "fill", parent.Fill), Color(element, "stroke", parent.Stroke),
                    Size(element, "stroke-width", parent.Width));
                if (element == root || element.Name.LocalName == "g")
                {
                    foreach (var child in element.Elements()) Draw(child, style, depth + 1);
                    return;
                }
                if (element.HasElements) throw Unsupported();
                if (element.Name.LocalName is "title" or "desc") return;
                using var path = Shape(element);
                if (style.Fill.Alpha > 0)
                {
                    paint.Style = SKPaintStyle.Fill;
                    paint.Color = style.Fill;
                    canvas.DrawPath(path, paint);
                }
                if (style.Stroke.Alpha > 0 && style.Width > 0)
                {
                    paint.Style = SKPaintStyle.Stroke;
                    paint.Color = style.Stroke;
                    paint.StrokeWidth = style.Width;
                    canvas.DrawPath(path, paint);
                }
            }
        });
    }

    private static SKPath Shape(XElement element)
    {
        float Get(string attr) => Size(element, attr, 0);
        if (element.Name.LocalName == "path")
        {
            var commands = element.Attribute("d")?.Value;
            if (commands is null or { Length: > 8192 }) throw Unsupported();
            return SKPath.ParseSvgPathData(commands) ?? throw Unsupported();
        }
        var shape = new SKPath();
        try
        {
            switch (element.Name.LocalName)
            {
                case "rect":
                    shape.AddRoundRect(SKRect.Create(Get("x"), Get("y"), Get("width"), Get("height")),
                        Get("rx"), Size(element, "ry", Get("rx")), SKPathDirection.Clockwise);
                    break;
                case "circle":
                    shape.AddCircle(Get("cx"), Get("cy"), Get("r"));
                    break;
                case "ellipse":
                    var cx = Get("cx"); var cy = Get("cy"); var rx = Get("rx"); var ry = Get("ry");
                    shape.AddOval(new SKRect(cx - rx, cy - ry, cx + rx, cy + ry));
                    break;
                case "line":
                    shape.MoveTo(Get("x1"), Get("y1"));
                    shape.LineTo(Get("x2"), Get("y2"));
                    break;
                case "polygon" or "polyline":
                    var points = Numbers(element.Attribute("points")?.Value ?? "");
                    if (points.Length < 4 || points.Length % 2 != 0) throw Unsupported();
                    shape.MoveTo(points[0], points[1]);
                    for (int i = 2; i < points.Length; i += 2) shape.LineTo(points[i], points[i + 1]);
                    if (element.Name.LocalName == "polygon") shape.Close();
                    break;
                default: throw Unsupported();
            }
            return shape;
        }
        catch
        {
            shape.Dispose();
            throw;
        }
    }

    private static SKColor Color(XElement element, string key, SKColor fallback)
    {
        var value = element.Attribute(key)?.Value;
        if (value is null) return fallback;
        if (value == "none") return SKColors.Transparent;
        if (value == "currentColor") return SKColors.Gray;
        // SVG places alpha last. Avalonia expects it first.
        if (value.StartsWith('#') && value.Length == 9) value = "#" + value[7..] + value[1..7];
        if (value.StartsWith('#') && value.Length == 5) value = "#" + value[4] + value[1..4];
        if (!Avalonia.Media.Color.TryParse(value, out var color)) throw Unsupported();
        return new SKColor(color.R, color.G, color.B, color.A);
    }

    private static float Size(XElement element, string key, float fallback) =>
        element.Attribute(key) is { } item ? Number(item.Value) : fallback;

    private static float[] Numbers(string text) =>
        text.Split([' ', ',', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries).Select(Number).ToArray();

    private static float Number(string value)
    {
        if (value.EndsWith("px", StringComparison.Ordinal)) value = value[..^2];
        return float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) &&
            Math.Abs(n) <= 1_000_000 ? n : throw Unsupported();
    }

    private static InvalidDataException Unsupported() => new("Only static SVG shapes and paths can be previewed.");
}
