namespace AL.Desktop;

/// <summary>What a short-lived connection reports reaches the window while its operation runs.</summary>
internal sealed class ForwardedReports : IDisposable
{
    private readonly SessionController source;
    private readonly Action<string, NoticeSeverity> said;

    internal ForwardedReports(SessionController source, Action<string, NoticeSeverity> said)
    {
        this.source = source;
        this.said = said;
        source.Reported += said;
    }

    public void Dispose() => source.Reported -= said;
}
