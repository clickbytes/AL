#if XTERM
using XTerm;
using XTerm.Options;
#else
using Devolutions.Terminal.Core;
#endif

namespace AL.VtCases;

internal sealed class Screen(int width) : IDisposable
{
#if XTERM
    private readonly Terminal terminal = new(new TerminalOptions { Cols = width, Rows = 5 });
    public void Feed(ReadOnlySpan<byte> bytes) => terminal.Write(bytes);
    public int Columns => terminal.Cols;
    public int X => terminal.Buffer.X;
    public int Y => terminal.Buffer.Y;
    public Slot Read(int x, int y)
    {
        var buffer = terminal.Buffer;
        var line = buffer.Lines[buffer.YBase + y] ?? throw new InvalidOperationException();
        var cell = line[x];
        return new Slot(cell.Content, cell.Width, cell.Width == 0);
    }
#else
    private readonly TerminalEngine terminal = new(width, 5);
    public void Feed(ReadOnlySpan<byte> bytes) => terminal.Feed(bytes);
    public int Columns => terminal.Columns;
    public int X => terminal.CursorX;
    public int Y => terminal.CursorY;
    public Slot Read(int x, int y)
    {
        var cell = terminal.Buffer.GetRow(y)[x];
        return new Slot(cell.Text, cell.DisplayWidth, cell.IsWideContinuation);
    }
#endif
    public int Rows => terminal.Rows;
    public void Resize(int columns) => terminal.Resize(columns, 5);
    public void Dispose() => terminal.Dispose();
}
