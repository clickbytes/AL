namespace AL.Desktop;

/// <summary>What a connection says to its window.</summary>
/// <param name="sessionLimit">The host refused because it has reached its session limit.</param>
internal delegate void SessionReport(string text, NoticeSeverity severity, bool sessionLimit = false);

/// <summary>What a short-lived connection reports reaches the window while its operation runs.</summary>
internal sealed class ForwardedReports : IDisposable
{
    private readonly SessionController source;
    private readonly SessionReport said;

    internal ForwardedReports(SessionController source, SessionReport said)
    {
        this.source = source;
        this.said = said;
        source.Reported += said;
    }

    public void Dispose() => source.Reported -= said;
}
