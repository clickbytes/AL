using Avalonia.Threading;

namespace AL.Desktop;

// Adapts a DevTerminal to the orchestration interface. Notify is marshalled because engines report from any thread.
internal sealed class BenchRunTarget(DevTerminal terminal) : IBenchTarget
{
    internal DevTerminal Terminal { get; } = terminal;
    public Guid Id => Terminal.Id;
    public string Label => Terminal.Label;
    public DevShell Shell => Terminal.Shell;
    public bool CanWrite => Terminal.CanWrite;
    public bool IsFocused => Terminal.IsFocused;
    public Task<bool> TypeAsync(string text) => Terminal.TypeAsync(text);

    public void Notify(string message, bool failed = false)
    {
        if (Dispatcher.UIThread.CheckAccess()) Terminal.Notify(message, failed);
        else Dispatcher.UIThread.Post(() => Terminal.Notify(message, failed));
    }
}
