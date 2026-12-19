namespace AL.PtyProbe;

internal sealed record Portion(int Offset, int Earliest, int Missing, byte[] Changes);

internal sealed class Tail
{
    internal const int Capacity = 8192;
    private readonly byte[] ring = new byte[Capacity];
    internal int Length { get; private set; }
    internal int Earliest => Math.Max(0, Length - Capacity);

    internal void Append(ReadOnlySpan<byte> slice)
    {
        while (!slice.IsEmpty)
        {
            int pos = Length % Capacity;
            int n = Math.Min(Capacity - pos, slice.Length);
            slice[..n].CopyTo(ring.AsSpan(pos));
            slice = slice[n..];
            Length = checked(Length + n);
        }
    }

    internal Portion Read(int since)
    {
        if (since < 0 || since > Length) throw new InvalidDataException("Invalid offset");
        if (since < Earliest) return new(Length, Earliest, Earliest - since, []);
        byte[] output = new byte[Length - since];
        int pos = since % Capacity;
        int n = Math.Min(Capacity - pos, output.Length);
        ring.AsSpan(pos, n).CopyTo(output);
        ring.AsSpan(0, output.Length - n).CopyTo(output.AsSpan(n));
        return new(Length, Earliest, 0, output);
    }
}
