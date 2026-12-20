using AL.Session.Client;

namespace AL.Desktop;

internal enum SessionCallFailureKind { Cancelled, ConnectionLost, Protocol, Report }

internal static class SessionCallFailure
{
    internal static SessionCallFailureKind Classify(Exception failure, CancellationToken lifetime,
        CancellationToken request = default, bool laneClosed = false) => failure switch
    {
        OperationCanceledException when lifetime.IsCancellationRequested ||
            (request.IsCancellationRequested && !laneClosed) =>
            SessionCallFailureKind.Cancelled,
        SessionLaneClosedException or IOException or InvalidDataException or TimeoutException or OperationCanceledException =>
            SessionCallFailureKind.ConnectionLost,
        SessionProtocolException => SessionCallFailureKind.Protocol,
        _ => SessionCallFailureKind.Report
    };
}
