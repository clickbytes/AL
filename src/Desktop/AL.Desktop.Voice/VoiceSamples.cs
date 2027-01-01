namespace AL.Desktop;

/// <summary>The audio of the one recording in progress, 16 kHz mono 16 bit. It stays in memory, is zeroed when the
/// recording ends and never reaches a file, a log or an error text.</summary>
internal sealed class VoiceSamples
{
    /// <summary>The 30 seconds that a recording of the worker holds at most.</summary>
    internal const int Capacity = 30 * 16000 * 2;
    private byte[] buffer = [];

    internal int Length { get; private set; }
    internal ReadOnlyMemory<byte> Audio => buffer.AsMemory(0, Length);
    internal bool Cleared => Length == 0 && !buffer.AsSpan().ContainsAnyExcept((byte)0);

    /// <summary>Takes the samples over and zeroes the block that carried them.</summary>
    internal void Add(byte[]? block)
    {
        if (block is null) return;
        if (buffer.Length == 0) buffer = new byte[Capacity];
        var count = Math.Min(block.Length, Capacity - Length);
        block.AsSpan(0, count).CopyTo(buffer.AsSpan(Length));
        Length += count;
        Array.Clear(block);
    }

    internal void Clear()
    {
        Array.Clear(buffer);
        Length = 0;
    }
}
