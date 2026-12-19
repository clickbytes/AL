using XTerm;
using XTerm.Buffer;

namespace AL.VtProbe;

internal static class Viewport
{
    public static BufferLine Row(this Terminal terminal, int y)
    {
        var buffer = terminal.Buffer;
        return buffer.Lines[buffer.YBase + y]
            ?? throw new InvalidOperationException($"Missing visible row {y}.");
    }
}
