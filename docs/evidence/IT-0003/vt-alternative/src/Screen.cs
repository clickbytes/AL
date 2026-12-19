#if XTERM
using XTerm;
using XTerm.Common;
using XTerm.Options;
#else
using Devolutions.Terminal.Core;
#endif

// Normalize only the common, visible state exercised by these recordings.
internal sealed class Screen(int cols, int rows) : IDisposable
{
#if XTERM
    private readonly Terminal engine = new(new TerminalOptions { Cols = cols, Rows = rows });
    public int Columns => engine.Cols;
    public int X => engine.Buffer.X;
    public int Y => engine.Buffer.Y;
    public bool Alternate => engine.IsAlternateBufferActive;
    private XTerm.Buffer.BufferLine Row(int y) =>
        engine.Buffer.Lines[engine.Buffer.YBase + y] ?? throw new InvalidOperationException();
    public string Line(int y) => Row(y).TranslateToString(trimRight: true);
    public int Foreground(int x)
    {
        var attributes = Row(0)[x].Attributes;
        return attributes.GetFgColorKind() switch
        {
            ColorMode.Default => -1,
            ColorMode.Palette16 => attributes.GetFgColor(),
            _ => -2
        };
    }
    private void Feed(ReadOnlySpan<byte> data) => engine.Write(data);
#else
    private readonly TerminalEngine engine = new(cols, rows);
    public int Columns => engine.Columns;
    public int X => engine.CursorX;
    public int Y => engine.CursorY;
    public bool Alternate => engine.AlternateBufferActive;
    public string Line(int y) =>
        string.Concat(engine.Buffer.GetRow(y).Select(c => c.IsBlank ? " " : c.Text)).TrimEnd();
    public int Foreground(int x)
    {
        var color = engine.Buffer.GetRow(0)[x].Attributes.Foreground;
        return color.Kind switch
        {
            ColorKind.Default => -1,
            ColorKind.Indexed => color.Index,
            _ => -2
        };
    }
    private void Feed(ReadOnlySpan<byte> data) => engine.Feed(data);
#endif
    public int Rows => engine.Rows;
    public void Resize(int width, int height) => engine.Resize(width, height);
    public void Dispose() => engine.Dispose();
    public void Write(ReadOnlySpan<byte> data, bool split)
    {
        if (!split)
            Feed(data);
        else
            for (int i = 0; i < data.Length; i++)
                Feed(data.Slice(i, 1));
    }
}
