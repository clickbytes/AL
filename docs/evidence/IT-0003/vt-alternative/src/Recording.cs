using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

internal static class Recording
{
    public static bool Check(JsonElement json, string id, string field, int cols, int rows)
    {
        var data = json.GetProperty(field).GetBytesFromBase64();
        using var block = new Screen(cols, rows);
        using var split = new Screen(cols, rows);
        using var whole = new Screen(cols, rows);
        int previous = 0, lastResize = 0, count = 0;
        bool ok = true;
        foreach (var step in json.GetProperty("Steps").EnumerateArray())
        {
            string? op = step.GetProperty("Operation").GetString();
            if (step.GetProperty("Session").GetString() != id || op is not ("observed" or "resize"))
                continue;
            int offset = step.GetProperty("OutputBytes").GetInt32();
            string marker = step.GetProperty("Value").GetString() ?? throw new JsonException();
            var part = data.AsSpan(previous, offset - previous);
            block.Write(part, false);
            split.Write(part, true);
            previous = offset;
            if (op == "resize")
            {
                var size = marker.Split('x');
                whole.Write(data.AsSpan(lastResize, offset - lastResize), false);
                lastResize = offset;
                foreach (var grid in new[] { block, split, whole })
                    grid.Resize(int.Parse(size[0]), int.Parse(size[1]));
                continue;
            }
            count++;
            bool visible = Enumerable.Range(0, block.Rows).Any(y => block.Line(y).Contains(marker, StringComparison.Ordinal));
            string hash = State(block);
            bool equal = hash == State(split);
            Console.WriteLine($"{id} offset={offset} visible={visible} splitEqual={equal} {hash}");
            ok &= visible && equal;
        }
        block.Write(data.AsSpan(previous), false);
        split.Write(data.AsSpan(previous), true);
        whole.Write(data.AsSpan(lastResize), false);
        string end = State(whole);
        bool same = end == State(block) && end == State(split);
        Console.WriteLine($"{id} final equal={same} {end}");
        return ok && same && lastResize > 0 && count == (id == "PS" ? 6 : 5);
    }

    private static string State(Screen screen)
    {
        string text = string.Join('\n', Enumerable.Range(0, screen.Rows).Select(screen.Line));
        string state = $"{screen.Columns},{screen.Rows},{screen.X},{screen.Y},{screen.Alternate}\n{text}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(state)));
    }
}
