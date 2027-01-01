using System.Text;

namespace AL.Bench;

/// <summary>Finds words in a byte stream, also a word that two reads split, and reports each occurrence once.</summary>
internal sealed class StreamScanner
{
    private const int ReadSize = 65536;
    private readonly string[] words;
    private readonly byte[][] patterns;
    private readonly byte[] buffer;
    private readonly int overlap;
    // The end of what was read before, which can be the start of a word.
    private int kept;

    internal StreamScanner(params string[] words)
    {
        this.words = words;
        patterns = words.Select(Encoding.ASCII.GetBytes).ToArray();
        overlap = patterns.Max(pattern => pattern.Length) - 1;
        buffer = new byte[overlap + ReadSize];
    }

    /// <summary>Where the next read goes.</summary>
    internal Memory<byte> Space => buffer.AsMemory(kept, ReadSize);

    /// <summary>The words that end in the <paramref name="read"/> new bytes.</summary>
    internal List<string> Take(int read)
    {
        var window = buffer.AsSpan(0, kept + read);
        List<string> found = [];
        for (var word = 0; word < words.Length; word++)
        {
            var pattern = patterns[word];
            // A word that ends before the new bytes was reported with the read that brought them.
            var from = Math.Max(0, kept - pattern.Length + 1);
            while (window[from..].IndexOf(pattern) is var at and >= 0)
            {
                found.Add(words[word]);
                from += at + pattern.Length;
            }
        }
        kept = Math.Min(overlap, window.Length);
        window[^kept..].CopyTo(buffer);
        return found;
    }
}
