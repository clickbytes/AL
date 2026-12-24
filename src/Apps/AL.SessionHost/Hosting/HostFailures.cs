namespace AL.SessionHost;

/// <summary>
/// The one place that receives failures the host survives. A reader of it must not write the message of an
/// exception anywhere: it can hold terminal content.
/// </summary>
internal static class HostFailures
{
    internal static event Action<string, Exception>? Reported;

    internal static void Report(string operation, Exception failure) => Reported?.Invoke(operation, failure);
}
