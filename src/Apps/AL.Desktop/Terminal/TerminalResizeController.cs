using Avalonia.Threading;

namespace AL.Desktop;

internal sealed class TerminalResizeController : IDisposable
{
    private readonly DispatcherTimer timer;
    private readonly Func<SessionTarget?> currentWriter;
    private long revision;
    private readonly SessionController controller;
    private readonly TerminalView terminal;
    private SessionTarget? writer;
    private (SessionTarget Target, (int Columns, int Rows) Grid)? pending;
    private bool disposed;

    internal TerminalResizeController(SessionController controller, TerminalView terminal,
        Func<SessionTarget?> currentWriter, int delayMilliseconds)
    {
        this.currentWriter = currentWriter;
        timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(delayMilliseconds) };
        this.controller = controller;
        this.terminal = terminal;
        timer.Tick += Apply;
    }

    internal void WriterChanged()
    {
        var next = currentWriter();
        if (writer == next) return;
        writer = next;
        Queue();
    }

    internal void Queue()
    {
        if (disposed) return;
        timer.Stop();
        revision++;
        pending = currentWriter() is { } target ? (target, terminal.GridSize) : null;
        if (pending.HasValue) timer.Start();
    }

    private void Apply(object? sender, EventArgs args) =>
        _ = UiCommand.RunAsync(ApplyAsync, "Resize terminal");

    private async Task ApplyAsync()
    {
        timer.Stop();
        var request = pending;
        pending = null;
        if (request is not { } resize) return;
        var scheduled = revision;
        bool Current() => !disposed && scheduled == revision && currentWriter() == resize.Target;
        if (Current()) await controller.ResizeAsync(resize.Grid, resize.Target, Current);
    }

    public void Dispose()
    {
        disposed = true;
        timer.Stop();
        timer.Tick -= Apply;
        pending = null;
    }
}
