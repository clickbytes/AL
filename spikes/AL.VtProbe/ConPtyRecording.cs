using System.Security.Cryptography;
using System.Text.Json;
using XTerm;

namespace AL.VtProbe;

// The controlled capture format of IT-0003. Only terminal output is replayed.
internal static class ConPtyRecording
{
    public static bool Verify(string path)
    {
        using var recording = JsonDocument.Parse(File.ReadAllBytes(path));
        var root = recording.RootElement;
        return Session(root, "PS", "Shell", 90, 24) & Session(root, "TUI", "Tui", 80, 25);
    }

    private static bool Session(JsonElement root, string id, string field, int cols, int rows)
    {
        byte[] data = root.GetProperty(field).GetBytesFromBase64();
        Console.WriteLine($"{id} size={cols}x{rows} bytes={data.Length} sha256={Convert.ToHexString(SHA256.HashData(data))}");
        using var whole = Replay.Open(cols, rows, [], false);
        using var blocked = Replay.Open(cols, rows, [], false);
        using var split = Replay.Open(cols, rows, [], false);
        int previous = 0, lastResize = 0, observations = 0;
        bool ok = true;
        foreach (var step in root.GetProperty("Steps").EnumerateArray())
        {
            if (step.GetProperty("Session").GetString() != id)
                continue;
            string? operation = step.GetProperty("Operation").GetString();
            if (operation is not ("observed" or "resize"))
                continue;
            int offset = step.GetProperty("OutputBytes").GetInt32();
            string value = step.GetProperty("Value").GetString() ?? throw new JsonException();
            var chunk = data.AsSpan(previous, offset - previous);
            Replay.Feed(blocked, chunk, false);
            Replay.Feed(split, chunk, true);
            previous = offset;
            if (operation == "resize")
            {
                whole.Write(data.AsSpan(lastResize, offset - lastResize));
                lastResize = offset;
                string[] size = value.Split('x');
                foreach (var terminal in new[] { whole, blocked, split })
                    terminal.Resize(int.Parse(size[0]), int.Parse(size[1]));
                Console.WriteLine($"offset={offset} resize={value}");
            }
            else
            {
                observations++;
                bool visible = Visible(blocked, value);
                string state = Replay.Fingerprint(blocked);
                bool equal = state == Replay.Fingerprint(split);
                Console.WriteLine($"offset={offset} visible={visible} splitEqual={equal} state={state}");
                ok &= visible && equal;
            }
        }

        whole.Write(data.AsSpan(lastResize));
        Replay.Feed(blocked, data.AsSpan(previous), false);
        Replay.Feed(split, data.AsSpan(previous), true);
        string final = Replay.Fingerprint(whole);
        bool same = final == Replay.Fingerprint(blocked) && final == Replay.Fingerprint(split);
        Console.WriteLine($"{id} final={final} equal={same}");
        return ok && same && lastResize > 0 && observations > 0;
    }

    private static bool Visible(Terminal terminal, string marker)
    {
        for (int row = 0; row < terminal.Rows; row++)
            if (terminal.Row(row).TranslateToString(trimRight: true).Contains(marker, StringComparison.Ordinal))
                return true;
        return false;
    }
}
