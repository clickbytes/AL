namespace AL.Desktop;

internal delegate BusyIndicator.Operation DevActivity(string label);

/// <summary>Cancellation belongs to one window. Each running tool links its own stop request to this token.</summary>
internal sealed class DevLifetime : IWindowLife, IDisposable
{
    private readonly IWindowLife window;
    private readonly CancellationTokenSource stop = new();

    internal DevLifetime(IWindowLife window)
    {
        this.window = window;
        Token = stop.Token;
    }

    internal CancellationToken Token { get; }
    public bool Ending => window.Ending || Token.IsCancellationRequested;

    public void Dispose()
    {
        if (Token.IsCancellationRequested) return;
        try { stop.Cancel(); }
        finally { stop.Dispose(); }
    }
}
