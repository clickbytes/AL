using System.Text.Json;

namespace AL.Desktop;

internal sealed record QuickJson(QuickJson.Node Root, string Caption) : QuickDocument(Caption)
{
    internal sealed record Node(string Label, IReadOnlyList<Node> Children);
    internal const int NodeLimit = 400;

    internal static QuickJson Parse(string text)
    {
        using var document = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 32 });
        int count = 0;
        bool clipped = false;
        var root = Read(document.RootElement, "JSON");
        return new(root, $"JSON · {count} nodes" + (clipped ? " · Partial preview" : ""));

        Node Read(JsonElement value, string name)
        {
            count++;
            var children = new List<Node>();
            var label = Shorten(name.ReplaceLineEndings(" "));
            switch (value.ValueKind)
            {
                case JsonValueKind.Array:
                    label += $"  [{value.GetArrayLength()}]";
                    foreach (var item in value.EnumerateArray())
                    {
                        if (count >= NodeLimit) { clipped = true; break; }
                        children.Add(Read(item, $"[{children.Count}]"));
                    }
                    break;
                case JsonValueKind.Object:
                    label += "  { }";
                    foreach (var property in value.EnumerateObject())
                    {
                        if (count >= NodeLimit) { clipped = true; break; }
                        children.Add(Read(property.Value, property.Name));
                    }
                    break;
                default:
                    label += "   " + Shorten(value.GetRawText());
                    break;
            }
            return new(label, children);
        }

        string Shorten(string value)
        {
            if (value.Length <= 512) return value;
            clipped = true;
            return value[..512] + "…";
        }
    }
}
