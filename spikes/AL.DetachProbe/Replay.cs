using System.Text.Json;

namespace AL.PtyProbe;

internal static class Replay
{
    internal static void Check()
    {
        var random = new Random(840);
        foreach (var size in new[] { 0, 1, 8191, 8192, 8193, 65536, 65537 })
        {
            var bytes = new byte[size];
            random.NextBytes(bytes);
            foreach (var block in new[] { 7, 8192, 32768 })
            {
                var tail = new Tail();
                for (int i = 0; i < size; i += block)
                    tail.Append(bytes.AsSpan(i, Math.Min(size - i, block)));
                int start = Math.Max(0, size - 8192);
                foreach (var pos in new[] { 0, start, Math.Max(0, size - 1), size })
                {
                    var r = tail.Read(pos);
                    if (r.Earliest != start || r.Offset != size || r.Missing != Math.Max(0, start - pos) ||
                        !r.Changes.AsSpan().SequenceEqual(bytes.AsSpan(pos < start ? size : pos)))
                        throw new Exception("Tail mismatch");
                }
                foreach (int bad in new[] { -1, size + 1 })
                {
                    try { tail.Read(bad); throw new Exception("Invalid offset"); }
                    catch (InvalidDataException) { }
                }
            }
        }
        Console.WriteLine("PASS 21 tail layouts, 84 reads, 42 invalid offsets");
    }

    internal static void Verify(string folder)
    {
        var raw = File.ReadAllBytes(Path.Combine(folder, "pty.bin"));
        var visits = File.ReadLines(Path.Combine(folder, "trace.jsonl")).Select(line =>
            JsonSerializer.Deserialize<JsonElement>(line)).Where(e => e.GetProperty("Kind").GetString() == "return")
            .Select(e => e.GetProperty("Data").Deserialize<Return>()!).ToArray();
        if (visits.Length is not (3 or 31)) throw new InvalidDataException("Visit count");
        foreach (int block in new[] { 1, 317, 8192 })
        {
            using var grid = new Grid();
            int pos = 0;
            foreach (var r in visits)
            {
                Match(r.Client.Welcome!, r.Client.Request.Offset);
                Match(r.Client.Echo!.State, r.Client.Welcome!.Data.Offset);
            }
            Console.WriteLine($"PASS {visits.Length*2} screen snapshots, feed block {block}, verified to {pos}");

            void Match(Observation sample, int previous)
            {
                Protocol.Validate(sample, previous);
                int end = sample.Data.Offset;
                if (end < pos || end > raw.Length) throw new InvalidDataException("Recording boundary");
                while (pos < end)
                {
                    int n = Math.Min(block, end - pos);
                    grid.Feed(raw.AsSpan(pos, n));
                    pos += n;
                }
                var observed = grid.Current();
                if (JsonSerializer.Serialize(observed) != JsonSerializer.Serialize(sample.Screen))
                    throw new InvalidDataException($"Screen at {pos}");
                if (sample.Data.Missing == 0 &&
                    !sample.Data.Changes.AsSpan().SequenceEqual(raw.AsSpan(previous, end - previous)))
                    throw new InvalidDataException("History differs");
            }
        }
    }
}
